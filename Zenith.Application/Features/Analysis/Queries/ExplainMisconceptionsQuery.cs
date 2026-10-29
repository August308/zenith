using Microsoft.Extensions.Caching.Memory;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Queries;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) "BẠN ĐANG HIỂU NHẦM ĐIỀU GÌ" — diễn giải các kiểu chọn sai lặp lại.
///
/// ━━ VÌ SAO ĐÁNG LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi thứ khác trong trang Phân tích đều trả lời câu hỏi "bạn yếu CHỖ NÀO". Cái này trả lời
/// câu hỏi khác hẳn và khó hơn nhiều: "bạn đang hiểu SAI CÁI GÌ". Dữ liệu để làm được điều đó
/// đã nằm sẵn trong cơ sở dữ liệu từ đầu — người học chọn phương án nào — nhưng chưa bao giờ
/// được đọc tới, chỉ dùng để so đúng/sai rồi bỏ.
///
/// ━━ MỘT LƯỢT GỌI CHO CẢ BÁO CÁO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Gom tối đa ba kiểu nhầm vào MỘT lời nhắc thay vì mỗi kiểu một lượt gọi. Vừa rẻ hơn ba lần,
/// vừa cho mô hình thấy bức tranh chung — mà đôi khi ba kiểu nhầm lại cùng một gốc.
///
/// Không có kiểu nhầm nào ⇒ KHÔNG gọi mô hình, trả về thông báo đọc được. Gọi AI để nhận lại
/// "không có gì để nói" là đốt tiền vô ích.
/// </summary>
public class ExplainMisconceptionsQuery
{
    public Guid UserId { get; set; }
}

public class ExplainMisconceptionsQueryHandler
{
    /// <summary>
    /// Số lượt làm bài GẦN NHẤT đưa vào phân tích.
    ///
    /// Bản đầu quét toàn bộ lịch sử, mà kho nạp kèm cả câu hỏi (Include Quiz.Questions): một
    /// người 400 lượt là bốn nghìn dòng câu hỏi đổ về bộ nhớ cho MỖI lần bấm. Sáu mươi lượt đủ
    /// để một kiểu nhầm lặp lại lộ ra, mà lại bỏ được những hiểu lầm người học đã sửa từ lâu —
    /// nên vừa nhẹ hơn vừa đúng hơn.
    /// </summary>
    public const int MaxAttempts = 60;

    /// <summary>
    /// Giữ kết quả trong 1 giờ. Đây là lượt gọi mô hình CÓ TÍNH TIỀN, và nội dung của nó chỉ
    /// đổi khi người học làm thêm bài — nên khoá đệm gồm cả số lượt và mốc lượt gần nhất.
    /// </summary>
    public static readonly TimeSpan CacheTtl = TimeSpan.FromHours(1);

    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly IMemoryCache _cache;

    public ExplainMisconceptionsQueryHandler(IUnitOfWork uow, IAiService ai, IMemoryCache cache)
    {
        _uow = uow;
        _ai = ai;
        _cache = cache;
    }

    public async Task<Result<string>> HandleAsync(ExplainMisconceptionsQuery query, CancellationToken ct = default)
    {
        var tatCa = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        if (tatCa.Count == 0)
            return Result<string>.Failure("Bạn chưa làm bài quiz nào — chưa có dữ liệu để phân tích.");

        // Kho trả về theo CompletedAt giảm dần ⇒ Take lấy đúng phần gần đây nhất.
        var luot = tatCa.Take(MaxAttempts).ToList();

        // Khoá đệm đổi ngay khi người học làm thêm một bài (số lượt + mốc lượt mới nhất), nên
        // không bao giờ trả lại một chẩn đoán đã lỗi thời sau khi họ vừa luyện xong.
        var khoa = $"misconc:{query.UserId:N}:{tatCa.Count}:{tatCa[0].CompletedAt.Ticks}";
        if (_cache.TryGetValue(khoa, out string? daCo) && !string.IsNullOrEmpty(daCo))
            return Result<string>.Success(daCo!);

        var bangChuDe = TopicCanonicalizer.BuildMap(
            luot.SelectMany(a => a.Quiz?.Questions ?? new List<Zenith.Domain.Entities.Question>())
                .Select(q => q.Topic));

        var kieuNham = DistractorAnalysis.Find(luot, bangChuDe);
        if (kieuNham.Count == 0)
            return Result<string>.Failure(
                "Chưa thấy kiểu nhầm nào lặp lại. Điều này là tốt: các câu bạn sai đang rải đều " +
                "chứ không dồn vào một hiểu lầm cố định nào.");

        var prompt = DistractorAnalysis.BuildPrompt(kieuNham);

        // Chỉ bọc ĐÚNG lời gọi mô hình — bọc cả khối trên thì một lỗi cơ sở dữ liệu thật cũng
        // bị nuốt và báo thành "trợ lý đang bận", sai chỗ và không ai tìm ra nguyên nhân.
        // OperationCanceledException để lọt ra ngoài: người dùng đóng tab không phải là lỗi.
        string raw;
        try
        {
            raw = await _ai.GenerateTextAsync(prompt, DistractorAnalysis.SystemPrompt, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return Result<string>.Failure("Chưa phân tích được lúc này — trợ lý đang bận. Hãy thử lại sau ít phút.");
        }

        var sach = (raw ?? string.Empty).Trim();
        if (sach.Length == 0)
            return Result<string>.Failure("Chưa phân tích được lúc này. Hãy thử lại sau ít phút.");
        if (sach.Length > 2000) sach = sach[..2000].TrimEnd() + "…";

        _cache.Set(khoa, sach, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheTtl,
            Size = 1
        });

        return Result<string>.Success(sach);
    }
}
