using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Tokens;

/// <summary>🆕 (2026-12-17, đợt 55) Cấu hình ví token dùng chung (singleton): hạn mức, gói nạp, có cho mô phỏng không.</summary>
public sealed record TokenSettings(TokenLimits Limits, IReadOnlyList<TokenPackage> Packages, bool AllowSimulated)
{
    public static TokenSettings Default { get; } = new(TokenLimits.Default, TokenCatalog.DefaultPackages, true);
}

/// <summary>Một dòng "token dùng vào việc gì" trên trang Token của bạn.</summary>
public sealed record TokenUsageRow(string Feature, string Label, long Tokens, int Calls, bool HasEstimate);

/// <summary>Một đơn nạp, dạng hiển thị (view không nhận entity — xem KienTrucTests).</summary>
public sealed record TokenOrderRow(Guid Id, string TxnRef, string PackageCode, string PackageName, long AmountVnd,
    long Tokens, string Provider, TopUpStatus Status, DateTime CreatedAtUtc, DateTime? PaidAtUtc, string? ResponseCode,
    string? Note);

public sealed record TokenPageData(TokenSnapshot Snapshot, IReadOnlyList<TokenUsageRow> Usage, long UsedInPeriod,
    int PeriodDays, IReadOnlyList<TokenOrderRow> Orders, IReadOnlyList<TokenPackage> Packages);

/// <summary>Kết quả xử lý phản hồi VNPay (IPN hoặc trang quay về).</summary>
public sealed record VnPayConfirmOutcome(string RspCode, TokenOrderRow? Order, VnPayResult? Result, bool CreditedNow);

/// <summary>Một người dùng trên trang quản trị token.</summary>
public sealed record AdminTokenUserRow(Guid UserId, string FullName, string Email, TokenSnapshot Snapshot,
    long LifetimeUsed, long LifetimePurchased);

public sealed record AdminTokenOverview(long UsedToday, long UsedThisWeek, int CallsThisWeek, long PaidRevenueVnd,
    IReadOnlyList<AdminTokenUserRow> Users, IReadOnlyList<(TokenOrderRow Order, string Email)> RecentOrders,
    IReadOnlyList<TokenUsageRow> UsageThisWeek);

/// <summary>
/// 🆕 (2026-12-17, đợt 55) ĐỌC VÀ GHI VÍ TOKEN. Mọi quyết định tính toán gọi sang <see cref="TokenBudget"/> (thuần, có
/// test); lớp này chỉ nạp dữ liệu, gọi luật, ghi lại — đúng cách RemediationService tách khỏi RemediationPolicy.
///
/// ━━ GHI ĐỒNG THỜI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi lần ghi ví đi theo một vòng: đọc ví CÓ theo dõi (GetByIdAsync) → tính → đổi Version → TrySaveChangesAsync.
/// Trả false (có người khác vừa ghi) ⇒ ClearTracking, đọc lại, tính lại. Ví chưa có mà hai lượt cùng tạo ⇒ lượt sau vấp
/// khoá chính (ngoại lệ, không phải va chạm) ⇒ bắt riêng ca đó rồi vòng lại, lần sau ví đã có.
/// </summary>
public class TokenService
{
    public const string ProviderVnPay = "VNPay";
    public const string ProviderSimulated = "Simulated";
    public const string ProviderAdmin = "Admin";

    /// <summary>Số đơn "chờ thanh toán" tối đa mỗi người trong 30 phút — bấm Nạp liên tục không được làm phình bảng đơn.</summary>
    public const int MaxPendingOrders = 5;
    public const int UsagePeriodDays = 7;
    public const long MaxGrantTokens = 100_000_000;
    private const int SoLanThu = 5;

    private readonly IUnitOfWork _uow;
    private readonly TokenSettings _cfg;

    public TokenService(IUnitOfWork uow, TokenSettings settings)
    {
        _uow = uow;
        _cfg = settings;
    }

    public TokenSettings Settings => _cfg;

    // ── Đọc ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<TokenSnapshot> GetSnapshotAsync(Guid userId, DateTime nowUtc, CancellationToken ct = default)
    {
        // Không theo dõi: đọc để hiển thị / để cổng quyết định, không ghi gì.
        var vi = await _uow.TokenWallets.FirstOrDefaultAsync(w => w.Id == userId, ct);
        return TokenBudget.Evaluate(TrangThai(vi), _cfg.Limits, nowUtc);
    }

    public async Task<TokenPageData> GetPageAsync(Guid userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var anh = await GetSnapshotAsync(userId, nowUtc, ct);
        var tu = nowUtc.AddDays(-UsagePeriodDays);
        var nhatKy = await _uow.TokenUsageLogs.FindAsync(l => l.UserId == userId && l.CreatedAt >= tu, ct);
        var don = (await _uow.TokenTopUpOrders.FindAsync(o => o.UserId == userId, ct))
            .OrderByDescending(o => o.CreatedAt).Take(12).Select(Dong).ToList();
        return new TokenPageData(anh, GomTheoChucNang(nhatKy), nhatKy.Sum(l => (long)l.TotalTokens), UsagePeriodDays,
            don, _cfg.Packages);
    }

    // ── Trừ token sau một lượt AI ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trừ token của một lượt gọi mô hình và ghi nhật ký. Trả null khi số token ≤ 0 hoặc ghi không được.</summary>
    public async Task<TokenCharge?> ChargeAsync(Guid userId, AiUsage usage, string feature, DateTime nowUtc,
        CancellationToken ct = default)
    {
        var tong = usage.TotalTokens;
        if (tong <= 0) return null;

        for (var lan = 0; lan < SoLanThu; lan++)
        {
            var (vi, moi) = await LayViTheoDoiAsync(userId, ct);
            var tru = TokenBudget.Charge(TrangThai(vi), _cfg.Limits, tong, nowUtc);
            GanTrangThai(vi, tru.After);
            vi.LifetimeUsed += tong;
            await _uow.TokenUsageLogs.AddAsync(new TokenUsageLog
            {
                UserId = userId,
                Feature = CatMa(feature),
                CreatedAt = nowUtc,
                PromptTokens = Math.Max(0, usage.PromptTokens),
                CompletionTokens = Math.Max(0, usage.CompletionTokens),
                TotalTokens = tong,
                // Phần vượt (xem TokenBudget) tính vào bộ đếm miễn phí nên ghi chung cột "từ miễn phí".
                FromFree = (int)Math.Min(int.MaxValue, tru.FromFree + tru.Overshoot),
                FromPaid = (int)Math.Min(int.MaxValue, tru.FromPaid),
                Estimated = usage.Estimated
            }, ct);
            if (await LuuAsync(moi, lan, ct)) return tru;
        }
        return null;
    }

    // ── Đơn nạp ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public TokenPackage? FindPackage(string? code) => _cfg.Packages.FirstOrDefault(p => p.Code == code);

    /// <summary>Tạo đơn "chờ thanh toán" cho một gói. Provider: VNPay hoặc Simulated.</summary>
    public async Task<Result<TokenOrderRow>> CreateOrderAsync(Guid userId, string? packageCode, string provider,
        DateTime nowUtc, CancellationToken ct = default)
    {
        if (provider != ProviderVnPay && provider != ProviderSimulated)
            return Result<TokenOrderRow>.Failure("Cách thanh toán không hợp lệ.", 400);
        if (provider == ProviderSimulated && !_cfg.AllowSimulated)
            return Result<TokenOrderRow>.Failure("Thanh toán mô phỏng đang tắt.", 400);
        var goi = FindPackage(packageCode);
        if (goi == null) return Result<TokenOrderRow>.Failure("Không tìm thấy gói nạp này.", 400);

        var tu = nowUtc.AddMinutes(-30);
        var dangCho = await _uow.TokenTopUpOrders.CountAsync(
            o => o.UserId == userId && o.Status == TopUpStatus.Pending && o.CreatedAt >= tu, ct);
        if (dangCho >= MaxPendingOrders)
            return Result<TokenOrderRow>.Failure(
                "Bạn đang có quá nhiều đơn nạp chưa hoàn tất. Hoàn tất hoặc chờ khoảng 30 phút rồi thử lại.", 429);

        for (var lan = 0; lan < 3; lan++)
        {
            var don = new TokenTopUpOrder
            {
                UserId = userId, TxnRef = TaoMaDon(nowUtc), PackageCode = goi.Code, AmountVnd = goi.AmountVnd,
                Tokens = goi.Tokens, Provider = provider, Status = TopUpStatus.Pending, CreatedAt = nowUtc
            };
            await _uow.TokenTopUpOrders.AddAsync(don, ct);
            try
            {
                await _uow.SaveChangesAsync(ct);
                return Result<TokenOrderRow>.Success(Dong(don));
            }
            catch (Exception) when (lan < 2)
            {
                // Trùng mã đơn (16 chữ số, hai đơn cùng giây cùng 4 số ngẫu nhiên) — hiếm, sinh mã khác rồi thử lại.
                _uow.ClearTracking();
            }
        }
        return Result<TokenOrderRow>.Failure("Không tạo được đơn nạp. Thử lại sau.", 500);
    }

    /// <summary>
    /// Xử lý phản hồi VNPay (IPN hoặc trang quay về — cùng bộ trường, cùng luật). Thứ tự kiểm đúng tài liệu VNPay:
    /// chữ ký → đơn có tồn tại → số tiền khớp → đơn còn chờ → cập nhật. Thành công ⇒ cộng token trong CÙNG lần ghi
    /// với trạng thái đơn: hoặc cả hai, hoặc không gì cả.
    /// </summary>
    public async Task<VnPayConfirmOutcome> ConfirmVnPayAsync(IEnumerable<KeyValuePair<string, string>> query,
        string hashSecret, DateTime nowUtc, CancellationToken ct = default)
    {
        var ds = query.ToList();
        if (!VnPay.VerifySignature(ds, hashSecret))
            return new VnPayConfirmOutcome(VnPayIpnCode.InvalidSignature, null, null, false);
        var kq = VnPay.ReadResult(ds);
        if (kq == null) return new VnPayConfirmOutcome(VnPayIpnCode.Unknown, null, null, false);

        for (var lan = 0; lan < SoLanThu; lan++)
        {
            var tim = await _uow.TokenTopUpOrders.FirstOrDefaultAsync(o => o.TxnRef == kq.TxnRef, ct);
            if (tim == null || tim.Provider != ProviderVnPay)
                return new VnPayConfirmOutcome(VnPayIpnCode.OrderNotFound, null, kq, false);
            if (tim.AmountVnd != kq.AmountVnd)
                return new VnPayConfirmOutcome(VnPayIpnCode.InvalidAmount, Dong(tim), kq, false);

            var don = await _uow.TokenTopUpOrders.GetByIdAsync(tim.Id, ct);
            if (don == null) return new VnPayConfirmOutcome(VnPayIpnCode.OrderNotFound, null, kq, false);
            if (don.Status != TopUpStatus.Pending)
                return new VnPayConfirmOutcome(VnPayIpnCode.AlreadyConfirmed, Dong(don), kq, false);

            don.ResponseCode = Cat(kq.ResponseCode, 8);
            don.ProviderTransactionNo = Cat(kq.TransactionNo, 40);
            don.BankCode = Cat(kq.BankCode, 20);
            var moi = false;
            if (kq.Success)
            {
                don.Status = TopUpStatus.Paid;
                don.PaidAtUtc = nowUtc;
                moi = await CongTokenAsync(don.UserId, don.Tokens, ct);
            }
            else
            {
                // 24 = người dùng tự huỷ trên trang VNPay; mọi mã khác là thất bại.
                don.Status = kq.ResponseCode == "24" ? TopUpStatus.Cancelled : TopUpStatus.Failed;
            }

            if (await LuuAsync(moi, lan, ct))
                return new VnPayConfirmOutcome(VnPayIpnCode.Confirmed, Dong(don), kq, kq.Success);
        }
        return new VnPayConfirmOutcome(VnPayIpnCode.Unknown, null, kq, false);
    }

    /// <summary>Hoàn tất (hoặc huỷ) một đơn THANH TOÁN MÔ PHỎNG của chính người dùng.</summary>
    public async Task<Result<TokenOrderRow>> CompleteSimulatedAsync(Guid userId, Guid orderId, bool pay, DateTime nowUtc,
        CancellationToken ct = default)
    {
        if (!_cfg.AllowSimulated) return Result<TokenOrderRow>.Failure("Thanh toán mô phỏng đang tắt.", 400);
        for (var lan = 0; lan < SoLanThu; lan++)
        {
            var don = await _uow.TokenTopUpOrders.GetByIdAsync(orderId, ct);
            // Đơn của người khác trả "không tìm thấy" chứ không "không có quyền": không xác nhận đơn đó có tồn tại.
            if (don == null || don.UserId != userId || don.Provider != ProviderSimulated)
                return Result<TokenOrderRow>.NotFound("Không tìm thấy đơn nạp.");
            if (don.Status != TopUpStatus.Pending)
                return Result<TokenOrderRow>.Success(Dong(don), "Đơn này đã được xử lý trước đó.");

            var moi = false;
            if (pay)
            {
                don.Status = TopUpStatus.Paid;
                don.PaidAtUtc = nowUtc;
                don.ResponseCode = "00";
                moi = await CongTokenAsync(userId, don.Tokens, ct);
            }
            else
            {
                don.Status = TopUpStatus.Cancelled;
                don.ResponseCode = "24";
            }
            if (await LuuAsync(moi, lan, ct))
                return Result<TokenOrderRow>.Success(Dong(don));
        }
        return Result<TokenOrderRow>.Failure("Hệ thống đang bận, thử lại sau.", 409);
    }

    public async Task<TokenOrderRow?> GetOrderAsync(Guid userId, Guid orderId, CancellationToken ct = default)
    {
        var don = await _uow.TokenTopUpOrders.FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, ct);
        return don == null ? null : Dong(don);
    }

    // ── Quản trị ────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Admin tặng token: ghi thành một đơn "Admin" đã thanh toán 0đ để mọi lần cộng đều có dấu vết ai, vì sao.</summary>
    public async Task<Result<TokenOrderRow>> GrantAsync(Guid adminId, Guid userId, long tokens, string? note,
        DateTime nowUtc, CancellationToken ct = default)
    {
        if (tokens <= 0 || tokens > MaxGrantTokens)
            return Result<TokenOrderRow>.Failure($"Số token phải từ 1 tới {TokenCatalog.Number(MaxGrantTokens)}.", 400);
        var nguoi = await _uow.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (nguoi == null) return Result<TokenOrderRow>.NotFound("Không tìm thấy người dùng.");

        for (var lan = 0; lan < SoLanThu; lan++)
        {
            var don = new TokenTopUpOrder
            {
                UserId = userId, TxnRef = TaoMaDon(nowUtc), PackageCode = "admin", AmountVnd = 0, Tokens = tokens,
                Provider = ProviderAdmin, Status = TopUpStatus.Paid, PaidAtUtc = nowUtc, CreatedAt = nowUtc,
                CreatedByAdminId = adminId, Note = Cat(note?.Trim(), 200)
            };
            await _uow.TokenTopUpOrders.AddAsync(don, ct);
            var moi = await CongTokenAsync(userId, tokens, ct);
            if (await LuuAsync(moi, lan, ct, laTaoDon: true)) return Result<TokenOrderRow>.Success(Dong(don));
        }
        return Result<TokenOrderRow>.Failure("Hệ thống đang bận, thử lại sau.", 409);
    }

    /// <summary>
    /// Admin đặt lại phần MIỄN PHÍ của một người: <paramref name="exhaust"/> = true ⇒ dùng hết phiên hiện tại (để trình
    /// diễn đường chặn → nạp → dùng tiếp mà không phải chat 100.000 token); false ⇒ trả phiên và tuần về 0.
    /// Không đụng tới token đã nạp.
    /// </summary>
    public async Task<bool> SetFreeUsageAsync(Guid userId, bool exhaust, DateTime nowUtc, CancellationToken ct = default)
    {
        if (!await _uow.Users.AnyAsync(u => u.Id == userId, ct)) return false;
        for (var lan = 0; lan < SoLanThu; lan++)
        {
            var (vi, moi) = await LayViTheoDoiAsync(userId, ct);
            if (exhaust)
            {
                vi.WindowStartedAtUtc = nowUtc;
                vi.WindowUsed = _cfg.Limits.WindowTokens;
                var dauTuan = TokenBudget.WeekStartUtc(nowUtc);
                if (vi.WeekStartUtc != dauTuan) { vi.WeekStartUtc = dauTuan; vi.WeekUsed = 0; }
            }
            else
            {
                vi.WindowStartedAtUtc = null;
                vi.WindowUsed = 0;
                vi.WeekStartUtc = TokenBudget.WeekStartUtc(nowUtc);
                vi.WeekUsed = 0;
            }
            if (await LuuAsync(moi, lan, ct)) return true;
        }
        return false;
    }

    public async Task<AdminTokenOverview> GetAdminOverviewAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var dauTuan = TokenBudget.WeekStartUtc(nowUtc);
        var dauNgay = VietnamTime.ToUtc(VietnamTime.FromUtc(nowUtc).Date);
        var nhatKyTuan = await _uow.TokenUsageLogs.FindAsync(l => l.CreatedAt >= dauTuan, ct);

        var cacVi = await _uow.TokenWallets.GetAllAsync(ct);
        var ma = cacVi.Select(v => v.Id).ToList();
        var nguoi = (await _uow.Users.FindAsync(u => ma.Contains(u.Id), ct)).ToDictionary(u => u.Id);
        var dong = cacVi
            .Where(v => nguoi.ContainsKey(v.Id))
            .Select(v => new AdminTokenUserRow(v.Id, nguoi[v.Id].FullName, nguoi[v.Id].Email,
                TokenBudget.Evaluate(TrangThai(v), _cfg.Limits, nowUtc), v.LifetimeUsed, v.LifetimePurchased))
            .OrderByDescending(r => r.Snapshot.WeekUsed).ThenByDescending(r => r.LifetimeUsed)
            .Take(50).ToList();

        var donGanDay = (await _uow.TokenTopUpOrders.FindAsync(o => o.CreatedAt >= nowUtc.AddDays(-30), ct))
            .OrderByDescending(o => o.CreatedAt).Take(30).ToList();
        var maDon = donGanDay.Select(o => o.UserId).Distinct().Where(id => !nguoi.ContainsKey(id)).ToList();
        foreach (var u in await _uow.Users.FindAsync(u => maDon.Contains(u.Id), ct)) nguoi[u.Id] = u;
        var doanhThu = (await _uow.TokenTopUpOrders.FindAsync(
            o => o.Status == TopUpStatus.Paid && o.Provider == ProviderVnPay, ct)).Sum(o => o.AmountVnd);

        return new AdminTokenOverview(
            nhatKyTuan.Where(l => l.CreatedAt >= dauNgay).Sum(l => (long)l.TotalTokens),
            nhatKyTuan.Sum(l => (long)l.TotalTokens),
            nhatKyTuan.Count,
            doanhThu,
            dong,
            donGanDay.Select(o => (Dong(o), nguoi.TryGetValue(o.UserId, out var u) ? u.Email : "—")).ToList(),
            GomTheoChucNang(nhatKyTuan));
    }

    // ── Phần dùng chung ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Cộng token vào ví (đang theo dõi). Trả true nếu ví vừa được tạo mới trong lần này.</summary>
    private async Task<bool> CongTokenAsync(Guid userId, long tokens, CancellationToken ct)
    {
        var (vi, moi) = await LayViTheoDoiAsync(userId, ct);
        GanTrangThai(vi, TokenBudget.Credit(TrangThai(vi), tokens));
        vi.LifetimePurchased += tokens;
        return moi;
    }

    /// <summary>Ví CÓ theo dõi (để Version cũ vào mệnh đề WHERE); chưa có thì tạo mới. Luôn đổi Version.</summary>
    private async Task<(TokenWallet Vi, bool Moi)> LayViTheoDoiAsync(Guid userId, CancellationToken ct)
    {
        var vi = await _uow.TokenWallets.GetByIdAsync(userId, ct);
        var moi = vi == null;
        if (vi == null)
        {
            vi = new TokenWallet { Id = userId };
            await _uow.TokenWallets.AddAsync(vi, ct);
        }
        vi.Version = Guid.NewGuid();
        return (vi, moi);
    }

    /// <summary>
    /// Lưu; false ⇒ đã ClearTracking, nơi gọi đọc lại và thử lần nữa. Ngoại lệ (không phải va chạm) chỉ được nuốt khi
    /// có lý do để tin là tạo trùng: ví vừa tạo mới (hai lượt đầu tiên cùng tạo) hoặc mã đơn mới trùng.
    /// </summary>
    private async Task<bool> LuuAsync(bool viMoi, int lan, CancellationToken ct, bool laTaoDon = false)
    {
        try
        {
            if (await _uow.TrySaveChangesAsync(ct)) return true;
        }
        catch (Exception) when ((viMoi || laTaoDon) && lan < SoLanThu - 1)
        {
            // rơi xuống dọn và thử lại
        }
        _uow.ClearTracking();
        return false;
    }

    private static WalletState TrangThai(TokenWallet? v) => v == null
        ? default
        : new WalletState(v.PaidBalance, v.WindowStartedAtUtc, v.WindowUsed, v.WeekStartUtc, v.WeekUsed);

    private static void GanTrangThai(TokenWallet v, WalletState s)
    {
        v.PaidBalance = s.Paid;
        v.WindowStartedAtUtc = s.WindowStartedAtUtc;
        v.WindowUsed = s.WindowUsed;
        v.WeekStartUtc = s.WeekStartUtc;
        v.WeekUsed = s.WeekUsed;
    }

    private IReadOnlyList<TokenUsageRow> GomTheoChucNang(IEnumerable<TokenUsageLog> nhatKy)
        => nhatKy.GroupBy(l => l.Feature)
            .Select(g => new TokenUsageRow(g.Key, TokenCatalog.FeatureLabel(g.Key), g.Sum(l => (long)l.TotalTokens),
                g.Count(), g.Any(l => l.Estimated)))
            .OrderByDescending(r => r.Tokens).ToList();

    private TokenOrderRow Dong(TokenTopUpOrder o)
    {
        var ten = o.Provider == ProviderAdmin ? "Admin tặng" : FindPackage(o.PackageCode)?.Name ?? o.PackageCode;
        return new TokenOrderRow(o.Id, o.TxnRef, o.PackageCode, ten, o.AmountVnd, o.Tokens, o.Provider, o.Status,
            o.CreatedAt, o.PaidAtUtc, o.ResponseCode, o.Note);
    }

    /// <summary>
    /// Mã đơn 16 chữ số: giờ Việt Nam yyMMddHHmmss + 4 số ngẫu nhiên. Chỉ chữ số vì VNPay nhận vnp_TxnRef chữ-số, và
    /// người dùng đọc được ngày giờ ngay trên mã khi cần đối chiếu. Chỉ mục duy nhất bắt trường hợp trùng.
    /// </summary>
    private static string TaoMaDon(DateTime nowUtc)
        => VietnamTime.FromUtc(nowUtc).ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture)
           + Random.Shared.Next(0, 10_000).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    private static string CatMa(string feature)
    {
        var s = string.IsNullOrWhiteSpace(feature) ? "Khac" : feature.Trim();
        return s.Length > 40 ? s[..40] : s;
    }

    private static string? Cat(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}
