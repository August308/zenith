using Zenith.Application.Features.Courses;
using Zenith.Application.Common;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Queries;

public class GetDocumentOutlineQuery
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }
}

/// <summary>Một mục của lộ trình, đã sẵn sàng cho view.</summary>
public class OutlineNodeDto
{
    public string Number { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int Depth { get; set; }

    /// <summary>Trang của trình đọc chứa đoạn đầu tiên của mục — để bấm vào là mở đúng chỗ.</summary>
    public int ReaderPage { get; set; }

    public int ChunkCount { get; set; }
    public int TotalQuestions { get; set; }
    public int CorrectCount { get; set; }
    public double? MasteryPercent { get; set; }
    public string MasteryLabel { get; set; } = string.Empty;
}

public class DocumentOutlineDto
{
    public Guid DocumentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public List<OutlineNodeDto> Nodes { get; set; } = new();

    /// <summary>
    /// Số mục CÓ ĐỦ dữ liệu để công bố mức thành thạo. View dùng để chọn giữa hai lời nhắn
    /// khác hẳn nhau: "chưa làm quiz nào về tài liệu này" và "đây là tiến độ của bạn".
    /// </summary>
    public int NodesWithData { get; set; }

    /// <summary>
    /// Tài liệu này có nhận diện được mục lục không. False nghĩa là văn bản gốc không có tiêu
    /// đề nào theo dạng nhận ra được (ảnh chụp trang sách đã OCR mất định dạng, ghi chép viết
    /// liền một mạch...). Đây là trạng thái BÌNH THƯỜNG, không phải lỗi — và view phải nói cho
    /// người dùng biết như vậy thay vì hiện một khung trống.
    /// </summary>
    public bool HasOutline => Nodes.Count > 0;
}

/// <summary>
/// 🆕 (2026-09-04, đợt 6) LỘ TRÌNH HỌC THEO MỤC LỤC TÀI LIỆU.
///
/// ━━ VÌ SAO DÙNG LẠI BuildReport THAY VÌ TỰ ĐẾM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Việc đếm "chủ đề này đúng bao nhiêu trên bao nhiêu câu" nghe thì tầm thường, nhưng nó có
/// hai cái bẫy đã từng làm sai số liệu trên toàn hệ thống:
///   ① Câu trong KHO DỰ TRỮ của bài thích ứng không được tính (xem AttemptScoring) — bỏ sót
///      luật này từng khiến biểu đồ radar báo người học yếu hơn thực tế.
///   ② Chấm đúng/sai phải dùng AnswerMatcher, không so chuỗi thô — nếu không thì mọi câu điền
///      khuyết gõ khác hoa/thường đều bị tính sai.
/// Cả hai luật đã nằm sẵn trong <see cref="GetWeaknessReportQueryHandler.BuildReport"/>. Viết
/// lại vòng đếm ở đây là tạo NƠI THỨ TƯ có thể sót — đúng cái đã xảy ra ba lần trước. Nên
/// handler này gọi thẳng hàm thuần đó và chỉ lấy phần TopicStats.
///
/// Cái giá phải trả: BuildReport tính thêm 8 mẫu hành vi và điểm rủi ro mà màn hình này không
/// dùng. Đó là vài phép tính trên dữ liệu ĐÃ nằm trong bộ nhớ, không thêm một lượt đi cơ sở
/// dữ liệu nào — rẻ hơn nhiều so với rủi ro số liệu lệch giữa hai màn hình.
/// </summary>
public class GetDocumentOutlineQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetDocumentOutlineQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<DocumentOutlineDto>> HandleAsync(
        GetDocumentOutlineQuery query, CancellationToken ct = default)
    {
        // 🔧 (2026-11-17, đợt 42) GetForReadingAsync thay GetWithChunksAsync: cùng một câu SQL nhưng không kéo lặp các cột
        // nặng của tài liệu (bản tóm lược, sơ đồ tư duy, tổng quan âm thanh) theo từng đoạn văn — xem chú thích ở
        // DocumentRepository. Màn này chỉ ĐỌC; mọi trường nó dùng đều có trong bản rút gọn.
        var doc = await _uow.Documents.GetForReadingAsync(query.DocumentId, ct);

        // Cùng một thông báo cho "không tồn tại" và "không phải của bạn" — phân biệt hai
        // trường hợp là để lộ tài liệu nào có thật trên hệ thống. Giống GetDocumentReaderQuery.
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, query.UserId, ct))
            return Result<DocumentOutlineDto>.NotFound("Không tìm thấy tài liệu này");

        var chunks = doc.Chunks
            .OrderBy(c => c.ChunkIndex)
            .Select(c => new DocumentOutline.ChunkRef(c.ChunkIndex, c.Content))
            .ToList();

        // 🔧 (2026-09-04) LỌC THEO ĐÚNG TÀI LIỆU ĐANG XEM.
        //
        // Bản đầu lấy TOÀN BỘ lượt làm bài của người dùng. Mà Question.Topic do AI đặt và rất
        // chung chung ("Định tuyến", "Giao thức"), nên một bài quiz làm trên tài liệu KHÁC sẽ
        // gắn số liệu của nó vào các mục của tài liệu này bất cứ khi nào từ ngữ trùng nhau.
        // Màn hình nói "lộ trình học CỦA TÀI LIỆU NÀY" mà số liệu lại pha từ nơi khác — và
        // càng sai nặng với người có nhiều tài liệu cùng môn, tức đúng nhóm người dùng đích.
        //
        // Quiz.DocumentId là nullable (quiz tạo tay không gắn tài liệu nào); những bài đó bị
        // loại, đúng ý: không có gì buộc chúng thuộc về tài liệu này.
        var allAttempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);
        var attempts = allAttempts
            // 🔧 (2026-09-28, đợt 18) `a.Quiz != null &&` đặt trước — hàm này GOM dữ liệu của MỌI
            // lượt làm bài, nên một bản ghi thiếu đề sẽ làm chết cả mục lục tài liệu, không phải
            // chỉ một dòng. Cùng lý do với GetWeaknessReportQuery.
            .Where(a => a.Quiz != null && a.Quiz.DocumentId == query.DocumentId)
            .ToList();

        var topicStats = GetWeaknessReportQueryHandler.BuildReport(attempts).TopicStats;

        var topicResults = topicStats
            .Select(t => new DocumentOutline.TopicResult(t.Topic, t.TotalQuestions, t.CorrectCount))
            .ToList();

        var nodes = DocumentOutline.Build(chunks, topicResults);

        return Result<DocumentOutlineDto>.Success(new DocumentOutlineDto
        {
            DocumentId = doc.Id,
            Title      = doc.Title,
            Nodes      = nodes.Select(n => new OutlineNodeDto
            {
                Number         = n.Number,
                Label          = n.Label,
                Depth          = n.Depth,

                // Quy chỉ số ĐOẠN về số TRANG của trình đọc ngay tại đây, dùng đúng hằng số
                // của trình đọc. Nếu view tự chia thì hai nơi sẽ lệch nhau ngay lần đầu ai đó
                // đổi ChunksPerPage, và triệu chứng là "bấm vào mục nhảy sai trang" — một lỗi
                // rất khó truy vì không có gì báo.
                ReaderPage     = n.FirstChunkIndex / GetDocumentReaderQueryHandler.ChunksPerPage,

                ChunkCount     = n.ChunkCount,
                TotalQuestions = n.TotalQuestions,
                CorrectCount   = n.CorrectCount,
                MasteryPercent = n.MasteryPercent,
                MasteryLabel   = n.MasteryLabel
            }).ToList(),

            NodesWithData = nodes.Count(n => n.MasteryPercent.HasValue)
        });
    }
}
