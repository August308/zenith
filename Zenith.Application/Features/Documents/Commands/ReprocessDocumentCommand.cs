using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

/// <summary>
/// 🆕 (2026-10-21, đợt 25) XỬ LÝ LẠI tài liệu: chạy lại toàn bộ đường đọc → chia đoạn → nhúng vector
/// → ghi Qdrant → tóm tắt cho một tài liệu (hoặc mọi tài liệu của người dùng).
///
/// Vì sao cần, ba tình huống thật:
///   1. Tài liệu bị LỖI vì sự cố tạm thời (AI quá tải, Cohere hết lượt, mất mạng). Trước đây cách
///      duy nhất là xoá rồi tải lên lại — mất ghi chú, mất quiz/thẻ đã gắn với tài liệu.
///   2. Tài liệu kẹt mãi ở "Đang xử lý" vì máy tắt giữa chừng (việc nền chết theo).
///   3. Chuyển từ Qdrant Cloud sang Qdrant chạy Docker trên máy để bảo vệ: kho vector mới RỖNG,
///      mọi tài liệu phải được đánh chỉ mục lại thì hỏi đáp mới tìm được theo ngữ nghĩa.
///
/// DocumentProcessingJob vốn đã tự dọn các đoạn và vector của lần chạy trước rồi làm lại từ đầu,
/// nên ở đây chỉ cần đặt lại trạng thái và xếp việc nền — không lặp lại logic xử lý.
/// </summary>
public class ReprocessDocumentCommand
{
    public Guid UserId { get; set; }

    /// <summary>Tài liệu cần xử lý lại. Null = mọi tài liệu của người dùng mà <see cref="ReprocessRules"/> cho phép.</summary>
    public Guid? DocumentId { get; set; }
}

/// <summary>Luật thuần (không I/O) quyết định tài liệu nào được phép xử lý lại — có test riêng.</summary>
public static class ReprocessRules
{
    /// <summary>
    /// Tài liệu "Đang xử lý" quá khoảng này coi như bị kẹt (việc nền đã chết). Một tài liệu 20MB
    /// với mô tả hình mất vài phút; 30 phút là dư sức cho lần chạy bình thường, nên quá mức đó gần
    /// như chắc chắn không còn ai đang xử lý nó nữa.
    /// </summary>
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Được xử lý lại khi: đã xong (Ready), đã lỗi (Failed), hoặc đang xử lý nhưng KẸT quá
    /// <see cref="StuckAfter"/>. Không cho khi đang xử lý bình thường — chạy chồng hai lượt thì
    /// lượt sau xoá đoạn của lượt trước giữa chừng, kết quả là tài liệu thiếu đoạn.
    /// </summary>
    public static bool CanReprocess(DocumentStatus status, DateTime updatedAtUtc, DateTime nowUtc)
        => status switch
        {
            DocumentStatus.Ready  => true,
            DocumentStatus.Failed => true,
            DocumentStatus.Processing or DocumentStatus.Uploading => nowUtc - updatedAtUtc >= StuckAfter,
            _ => false
        };

    /// <summary>
    /// 🆕 (2026-11-30, đợt 47) Tài liệu có TỆP GỐC để đọc lại hay không.
    ///
    /// Tài liệu mẫu (DemoSeeder, khoá học mẫu của DemoAccountSeeder) được ghi thẳng các đoạn vào CSDL, không có tệp trên
    /// Cloudinary (FilePath rỗng). Trước đợt này nút "Xử lý lại" vẫn nhận chúng: trạng thái bị đặt "Đang xử lý", việc nền
    /// tải tệp rỗng ⇒ lỗi ⇒ tài liệu chuyển "Lỗi" và mất luôn phần đọc + hỏi đáp. Nguy hiểm nhất là nút "Đánh chỉ mục lại
    /// tất cả" — đúng nút sẽ bấm sau khi chuyển sang cụm Qdrant mới — làm hỏng MỌI tài liệu mẫu cùng lúc, ngay trước buổi
    /// giảng viên chấm. Không có tệp gốc thì xử lý lại không thể làm ra gì tốt hơn bản đang có, nên loại hẳn.
    /// </summary>
    public static bool HasSourceFile(string? filePath) => !string.IsNullOrWhiteSpace(filePath);
}

public class ReprocessDocumentCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IBackgroundJobService _jobs;
    private readonly ILogger<ReprocessDocumentCommandHandler> _logger;

    public ReprocessDocumentCommandHandler(IUnitOfWork uow, IBackgroundJobService jobs,
        ILogger<ReprocessDocumentCommandHandler> logger)
    {
        _uow = uow; _jobs = jobs; _logger = logger;
    }

    /// <summary>Trả về số tài liệu đã xếp lịch xử lý lại.</summary>
    public async Task<Result<int>> HandleAsync(ReprocessDocumentCommand command, CancellationToken ct = default)
    {
        var bayGio = DateTime.UtcNow;

        // Bước 1: lấy danh sách tài liệu cần xét — một tài liệu cụ thể, hoặc tất cả của người dùng.
        List<Zenith.Domain.Entities.Document> canXet;
        if (command.DocumentId is Guid maTaiLieu)
        {
            var doc = await _uow.Documents.GetByIdAsync(maTaiLieu, ct);
            // Không phải của mình thì trả "không tìm thấy" — không tiết lộ là tài liệu có tồn tại.
            if (doc == null || doc.UserId != command.UserId)
                return Result<int>.NotFound("Không tìm thấy tài liệu");
            // 🆕 (2026-11-30, đợt 47) Xem ReprocessRules.HasSourceFile — chặn TRƯỚC khi đổi trạng thái.
            if (!ReprocessRules.HasSourceFile(doc.FilePath))
                return Result<int>.Failure("Tài liệu mẫu không có tệp gốc nên không cần (và không thể) xử lý lại.");
            if (!ReprocessRules.CanReprocess(doc.Status, doc.UpdatedAt, bayGio))
                return Result<int>.Failure("Tài liệu đang được xử lý — đợi xong rồi hãy thử lại.");
            canXet = new List<Zenith.Domain.Entities.Document> { doc };
        }
        else
        {
            canXet = (await _uow.Documents.GetByUserIdAsync(command.UserId, ct))
                // 🔧 (2026-11-30, đợt 47) Bỏ qua tài liệu không có tệp gốc (tài liệu mẫu) — xem HasSourceFile.
                .Where(d => ReprocessRules.HasSourceFile(d.FilePath) && ReprocessRules.CanReprocess(d.Status, d.UpdatedAt, bayGio))
                .ToList();
            if (canXet.Count == 0)
                return Result<int>.Failure("Không có tài liệu nào cần xử lý lại.");
        }

        // Bước 2: đặt lại trạng thái "Đang xử lý" và LƯU trước khi xếp việc nền. Thứ tự này quan
        // trọng: nếu xếp việc trước, việc nền có thể chạy xong trước cả khi ta lưu, rồi bị dòng
        // lưu này ghi đè trạng thái Ready thành Processing — tài liệu kẹt mãi.
        foreach (var d in canXet)
        {
            d.Status = DocumentStatus.Processing;
            d.ErrorMessage = null;
            await _uow.Documents.UpdateAsync(d, ct);
        }
        await _uow.SaveChangesAsync(ct);

        // Bước 3: xếp việc nền cho từng tài liệu. Một tài liệu xếp hỏng thì đánh dấu lỗi riêng nó,
        // không làm hỏng cả loạt.
        var daXep = 0;
        foreach (var d in canXet)
        {
            try
            {
                _jobs.EnqueueDocumentProcessing(d.Id);
                daXep++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không xếp được việc xử lý lại cho tài liệu {DocId}", d.Id);
                d.Status = DocumentStatus.Failed;
                d.ErrorMessage = "Không xếp được việc xử lý nền. Hãy thử lại sau ít phút.";
                await _uow.Documents.UpdateAsync(d, ct);
            }
        }
        if (daXep < canXet.Count) await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId, "ReprocessDoc:" + daXep, null, ct);
        await _uow.SaveChangesAsync(ct);

        return daXep == 0
            ? Result<int>.Failure("Không xếp được việc xử lý tài liệu. Hãy thử lại sau ít phút.")
            : Result<int>.Success(daXep, daXep == 1
                ? "Đang xử lý lại tài liệu — bạn sẽ thấy thông báo khi xong."
                : $"Đang xử lý lại {daXep} tài liệu — mỗi tài liệu xong sẽ có thông báo.");
    }
}
