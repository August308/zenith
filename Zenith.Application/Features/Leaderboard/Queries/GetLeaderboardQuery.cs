using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Leaderboard;
using Zenith.Domain.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Leaderboard.Queries;

public class GetLeaderboardQuery
{
    public Guid UserId { get; set; }
    public string Period { get; set; } = "all"; // "all" | "week" | "month"
}

/// <summary>
/// 🆕 (2026-08-25) ♻️ Ý tưởng port từ EduRAG.LeaderboardController — xếp hạng theo điểm quiz
/// trung bình trong kỳ đã chọn (không dùng XpPoints làm tiêu chí xếp hạng vì XP là số cộng dồn
/// suốt đời, không lọc được theo "tuần này/tháng này"; XP/Level chỉ hiển thị như thông tin phụ
/// trên mỗi dòng). Tính hoàn toàn trong bộ nhớ (in-memory GroupBy) — đủ nhanh với quy mô app
/// hiện tại; nếu số user lớn lên nhiều, có thể chuyển sang aggregate query ở DB sau.
/// </summary>
public class GetLeaderboardQueryHandler
{
    private const int TopN = 50;
    private readonly IUnitOfWork _uow;
    public GetLeaderboardQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<LeaderboardDto>> HandleAsync(GetLeaderboardQuery query, CancellationToken ct = default)
    {
        DateTime? since = query.Period switch
        {
            "week" => DateTime.UtcNow.AddDays(-7),
            "month" => DateTime.UtcNow.AddMonths(-1),
            _ => null
        };

        // 🔧 (2026-09-19) Phép gộp chạy DƯỚI cơ sở dữ liệu. Bản cũ kéo TOÀN BỘ bảng QuizAttempts
        // (kỳ "Tất cả" không có mệnh đề WHERE nào) cùng TOÀN BỘ bảng Users về bộ nhớ, gộp rồi lấy
        // 50 dòng. Chú thích cũ ngay trên lớp này đã tự nhận "nếu số user lớn lên có thể chuyển
        // sang aggregate query" — với một lớp 200 sinh viên thì đã quá mốc đó rồi.
        var rows = await _uow.Quizzes.GetLeaderboardRowsAsync(since, ct);
        if (rows.Count == 0)
        {
            return Result<LeaderboardDto>.Success(new LeaderboardDto { Period = query.Period }, "Chưa có dữ liệu trong kỳ này");
        }

        // Chỉ nạp hồ sơ của NHỮNG NGƯỜI có mặt trong kết quả gộp, không nạp cả bảng người dùng.
        //
        // 🔧 (2026-09-20, đợt 17) NẠP THEO LÔ thay vì một Contains cho cả danh sách.
        //
        // 🔧 (2026-09-28, đợt 18) SỬA LẠI PHẦN GIẢI THÍCH — bản đợt 17 nói quá chắc chắn.
        //
        // Đợt 17 viết rằng EF Core dịch Contains thành "mỗi ID một tham số" và trần 2.100 tham số
        // của SQL Server sẽ làm trang NÉM LỖI. Điều đó đúng với EF Core 7 trở xuống; EF Core 8
        // (bản dự án đang dùng) mặc định gói cả bộ sưu tập thành MỘT tham số JSON và mở bằng
        // OPENJSON, nên trần 2.100 không còn là nguyên nhân sụp.
        //
        // Vậy có còn cần chia lô? Có, nhưng vì lý do khác và nhẹ hơn: một mệnh đề IN với hàng
        // nghìn phần tử vẫn sinh kế hoạch truy vấn xấu, và cách gói tham số là chi tiết cài đặt
        // của EF — nó đã đổi một lần giữa hai phiên bản thì có thể đổi nữa. Chia lô không phụ
        // thuộc vào chi tiết đó.
        //
        // Ghi lại sai sót này thay vì lặng lẽ sửa: một chú thích nói chắc chắn về cơ chế bên
        // trong thư viện là thứ người phản biện kiểm được, và kiểm ra sai thì mất tin cả bài.
        //
        // Đã loại phương án nối bảng thẳng trong truy vấn gộp: GetLeaderboardRowsAsync nằm ở
        // tầng kho dữ liệu và cố tình chỉ trả về số liệu thuần, không mang theo hồ sơ người dùng.
        var idNguoi = rows.Select(r => r.UserId).ToList();
        var userMap = new Dictionary<Guid, Zenith.Domain.Entities.User>();
        foreach (var lo in ChiaLo(idNguoi, KichThuocLo))
        {
            // 🔧 (2026-09-28, đợt 18) BỎ dòng `var loNay = lo;` và chú thích đi kèm.
            // Chú thích đó nói bao đóng "bắt BIẾN chứ không bắt giá trị" — sai về ngôn ngữ: từ
            // C# 5, biến vòng lặp foreach được cấp phát lại mỗi lần lặp, nên không có chuyện
            // mọi lô cùng lọc theo lô cuối. Dòng gán là mã chết, và chú thích sai về C# là thứ
            // người phản biện đọc ra ngay.
            foreach (var u in await _uow.Users.FindAsync(x => lo.Contains(x.Id), ct))
                userMap[u.Id] = u;
        }

        var ranked = rows
            .Where(r => userMap.ContainsKey(r.UserId) && userMap[r.UserId].IsActive) // bỏ user đã bị khoá/xoá
            .Select(r =>
            {
                var user = userMap[r.UserId];
                return new LeaderboardEntryDto
                {
                    UserId = r.UserId,
                    FullName = user.FullName,
                    AvatarUrl = user.AvatarUrl,
                    AttemptCount = r.AttemptCount,
                    AverageScore = Math.Round(r.AverageScore, 1),
                    BestScore = r.BestScore,
                    XpPoints = user.XpPoints,
                    Level = LevelCalculator.CalculateLevel(user.XpPoints)
                };
            })
            // Xếp theo điểm TB giảm dần; hoà thì ai làm nhiều bài hơn (chăm hơn) xếp trên.
            .OrderByDescending(e => e.AverageScore)
            .ThenByDescending(e => e.AttemptCount)
            .ToList();

        for (int i = 0; i < ranked.Count; i++)
        {
            ranked[i].Rank = i + 1;
            ranked[i].IsCurrentUser = ranked[i].UserId == query.UserId;
        }

        var dto = new LeaderboardDto
        {
            Period = query.Period,
            TotalRankedUsers = ranked.Count,
            TopEntries = ranked.Take(TopN).ToList(),
            MyEntry = ranked.FirstOrDefault(e => e.UserId == query.UserId)
        };

        return Result<LeaderboardDto>.Success(dto);
    }

    /// <summary>
    /// Số ID tối đa cho mỗi truy vấn nạp hồ sơ.
    ///
    /// 1.000 là con số đủ nhỏ để mệnh đề IN còn sinh được kế hoạch truy vấn tử tế, và đủ lớn để
    /// một lớp hay một khoá bình thường chỉ cần đúng một lượt truy vấn. Cũng nằm an toàn dưới
    /// trần 2.100 tham số của SQL Server trong trường hợp một phiên bản EF Core nào đó quay lại
    /// cách gói mỗi ID một tham số.
    /// </summary>
    private const int KichThuocLo = 1000;

    /// <summary>Cắt danh sách thành từng lô. Thuần, không I/O — xem LeaderboardBatchTests.</summary>
    public static IEnumerable<List<T>> ChiaLo<T>(IReadOnlyList<T> nguon, int kichThuoc)
    {
        if (nguon is null || nguon.Count == 0) yield break;
        // Chặn kích thước lô phi lý (0 hoặc âm) — nếu không thì vòng lặp chạy mãi không dừng,
        // treo cả tiến trình chứ không ném lỗi để ai đó nhìn thấy.
        if (kichThuoc < 1) kichThuoc = 1;

        for (var i = 0; i < nguon.Count; i += kichThuoc)
        {
            var n = Math.Min(kichThuoc, nguon.Count - i);
            var lo = new List<T>(n);
            for (var j = 0; j < n; j++) lo.Add(nguon[i + j]);
            yield return lo;
        }
    }
}
