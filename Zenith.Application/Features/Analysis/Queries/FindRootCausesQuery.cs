using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Queries;

/// <summary>
/// 🆕 (2026-09-19, đợt 16) "GỐC RỄ NẰM Ở ĐÂU" — truy ngược chỗ yếu xuống kiến thức nền.
///
/// ━━ VÌ SAO ĐÁNG LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trang Phân tích đang trả lời "bạn yếu chỗ nào" và "bạn hiểu nhầm cái gì". Còn thiếu câu
/// thứ ba, và là câu quyết định người học nên làm gì TRƯỚC: "nên bắt đầu từ đâu". Ôn 3NF mười
/// lần không sửa được lỗi gốc nằm ở phụ thuộc hàm — nhưng không có bản đồ khái niệm thì hệ
/// thống không thể biết điều đó.
///
/// ━━ MỘT LƯỢT GỌI, DÙNG LẠI TRONG NGÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Quan hệ tiên quyết giữa các khái niệm KHÔNG đổi theo từng lượt làm bài — nó là tính chất
/// của môn học, không phải của người học. Nên đồ thị được dựng một lần rồi dùng lại cho tới
/// khi DANH SÁCH CHỦ ĐỀ đổi (người học tải thêm tài liệu mới). Cái đổi mỗi lần mở trang chỉ
/// là "chủ đề nào đang yếu", và phần đó tính cục bộ, không tốn lượt gọi nào.
///
/// Bộ nhớ đệm nằm trong tiến trình (xem <see cref="IPrerequisiteMapCache"/>): khởi động lại
/// máy chủ là mất, lần mở trang kế tiếp dựng lại. Cùng lựa chọn với phòng thi đấu — hỏng nhìn
/// thấy được và tự lành, đổi lấy việc không phải thêm bảng và migration cho một dữ liệu suy
/// ra được.
/// </summary>
public class FindRootCausesQuery
{
    public Guid UserId { get; set; }
}

/// <summary>
/// Kho đồ thị tiên quyết. Đặt interface ở tầng Ứng dụng, cài đặt ở Hạ tầng — tầng này không
/// được biết bộ nhớ đệm hiện thực bằng gì.
/// </summary>
public interface IPrerequisiteMapCache
{
    /// <summary>Lấy đồ thị đã dựng cho đúng BỘ CHỦ ĐỀ này, hoặc null nếu chưa có / đã cũ.</summary>
    IReadOnlyList<PrerequisiteMap.Edge>? TryGet(Guid userId, IReadOnlyList<string> topics);

    /// <summary>Ghi lại đồ thị vừa dựng.</summary>
    void Set(Guid userId, IReadOnlyList<string> topics, IReadOnlyList<PrerequisiteMap.Edge> edges);
}

/// <summary>Kết quả: các chuỗi gốc rễ, kèm câu mô tả sẵn để hiển thị.</summary>
public sealed record RootCauseDto(string WeakTopic, string Root, List<string> Path, string Description);

public class FindRootCausesQueryHandler
{
    /// <summary>
    /// Ngưỡng gọi là "đang yếu": CẬN TRÊN của khoảng tin cậy còn dưới 70%.
    ///
    /// Dùng cận trên chứ không dùng tỉ lệ thô, và trùng đúng ngưỡng mà GetWeaknessReportQuery
    /// dùng để gắn nhãn yếu. Hai nơi lệch ngưỡng thì người học sẽ thấy một chủ đề bị gọi là
    /// yếu ở khối này nhưng lại xanh ở khối ngay bên trên — mâu thuẫn ngay trong một màn hình.
    /// </summary>
    public const double WeakUpperBound = 70.0;

    /// <summary>Số chuỗi gốc rễ hiển thị. Ba là đủ để hành động, nhiều hơn thành danh sách việc.</summary>
    public const int MaxChains = 3;

    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly IPrerequisiteMapCache _cache;

    public FindRootCausesQueryHandler(IUnitOfWork uow, IAiService ai, IPrerequisiteMapCache cache)
    {
        _uow = uow;
        _ai = ai;
        _cache = cache;
    }

    public async Task<Result<List<RootCauseDto>>> HandleAsync(FindRootCausesQuery query, CancellationToken ct = default)
    {
        var luot = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        if (luot.Count == 0)
            return Result<List<RootCauseDto>>.Failure("Bạn chưa làm bài quiz nào — chưa có gì để truy gốc rễ.");

        // Dùng CHÍNH báo cáo điểm yếu, không tự tính lại: nếu tính lại thì hai khối trên cùng
        // một trang có thể nói khác nhau về cùng một chủ đề.
        var baoCao = GetWeaknessReportQueryHandler.BuildReport(luot);

        // Làm sạch tên chủ đề NGAY TỪ ĐẦU và dùng bản đã sạch cho tất cả các bước sau.
        //
        // Vì sao không chỉ làm sạch lúc dựng lời nhắc: nếu lời nhắc gửi đi tên đã cắt gọn còn
        // danh sách đối chiếu lại giữ tên gốc, thì mọi cạnh mô hình trả về đều bị lọc sạch và
        // tính năng im lặng không bao giờ ra kết quả. Cả ba chỗ — lời nhắc, bộ lọc, hiển thị —
        // phải nói cùng một thứ tiếng.
        var chuDe = baoCao.TopicStats.Select(t => PrerequisiteMap.CleanTopic(t.Topic))
                          .Where(t => t.Length > 0)
                          .Distinct(StringComparer.Ordinal).ToList();
        if (chuDe.Count < 3)
            return Result<List<RootCauseDto>>.Failure(
                "Cần ít nhất 3 chủ đề khác nhau mới dựng được bản đồ kiến thức. Hãy làm thêm vài bài quiz.");

        // Chủ đề đang yếu = cận trên còn dưới ngưỡng VÀ đã đủ chứng cứ.
        var dangYeu = new HashSet<string>(
            baoCao.TopicStats.Where(t => t.IsConfident && t.UpperBound < WeakUpperBound)
                  .Select(t => PrerequisiteMap.CleanTopic(t.Topic)),
            StringComparer.OrdinalIgnoreCase);
        if (dangYeu.Count == 0)
            return Result<List<RootCauseDto>>.Failure(
                "Chưa có chủ đề nào đủ chứng cứ để gọi là yếu — chưa cần truy gốc rễ. Tin tốt đấy.");

        var doThi = _cache.TryGet(query.UserId, chuDe);
        if (doThi == null)
        {
            string raw;
            try
            {
                raw = await _ai.GenerateTextAsync(PrerequisiteMap.BuildPrompt(chuDe), SystemPrompt, ct);
            }
            catch (OperationCanceledException) { throw; }   // người dùng đóng tab — không phải lỗi
            catch (Exception)
            {
                return Result<List<RootCauseDto>>.Failure("Trợ lý đang bận, chưa dựng được bản đồ kiến thức. Thử lại sau nhé.");
            }

            // knownTopics: chặn mô hình bịa ra khái niệm không có trong bài của người học —
            // lời khuyên "học X trước" với X không tồn tại còn tệ hơn là không khuyên gì.
            doThi = PrerequisiteMap.Parse(raw, chuDe);

            // ⚠️ CHỈ ĐỆM KHI CÓ KẾT QUẢ. Parse trả về danh sách rỗng trong nhiều tình huống rất
            // hay gặp: mô hình trả lời lạc đề, JSON hỏng, hoặc nó sửa lại dấu tiếng Việt trong
            // tên chủ đề nên mọi cạnh bị lọc. Đệm một lần hỏng như vậy là tính năng này CHẾT
            // suốt 24 giờ với người đó, mà thông báo lại nói sai sự thật ("các chủ đề của bạn
            // không phụ thuộc nhau"). Rỗng thì để lần bấm sau thử lại.
            if (doThi.Count > 0) _cache.Set(query.UserId, chuDe, doThi);
        }

        // Xét chủ đề yếu theo thứ tự YẾU NHẤT TRƯỚC, để nếu chỉ hiện ba dòng thì đó là ba dòng
        // đáng đọc nhất.
        var thuTuYeu = baoCao.TopicStats
            .Select(t => new { Ten = PrerequisiteMap.CleanTopic(t.Topic), t.UpperBound })
            .Where(t => dangYeu.Contains(t.Ten))
            .OrderBy(t => t.UpperBound)
            .Select(t => t.Ten)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var chuoi = PrerequisiteMap.FindAll(doThi, thuTuYeu, dangYeu.Contains, MaxChains);
        if (chuoi.Count == 0)
            return Result<List<RootCauseDto>>.Failure(
                "Các chủ đề bạn đang yếu không phụ thuộc lẫn nhau — cứ ôn lần lượt theo danh sách ở trên.");

        return Result<List<RootCauseDto>>.Success(
            chuoi.Select(c => new RootCauseDto(c.WeakTopic, c.Root, c.Path, PrerequisiteMap.Describe(c))).ToList());
    }

    private const string SystemPrompt =
        "Bạn là trợ giảng phân tích cấu trúc kiến thức của một môn học. Bạn chỉ trả về JSON đúng " +
        "định dạng được yêu cầu, không thêm lời dẫn, không bọc trong khối mã. Nếu không chắc chắn " +
        "về một quan hệ tiên quyết thì bỏ qua quan hệ đó — thà thiếu còn hơn sai.";
}
