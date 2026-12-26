using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Document;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Documents.Commands;

public class UploadDocumentCommand
{
    public Guid   UserId      { get; set; }
    public string Title       { get; set; } = string.Empty;
    public Stream FileStream  { get; set; } = Stream.Null;
    public string FileName    { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long   FileSize    { get; set; }
}

public class UploadDocumentCommandHandler
{
    private readonly IUnitOfWork          _uow;
    private readonly IStorageService      _storage;
    private readonly INotificationService _notify;
    private readonly IBackgroundJobService _jobs;
    private readonly ILogger<UploadDocumentCommandHandler> _logger;

    public UploadDocumentCommandHandler(IUnitOfWork uow, IStorageService storage, INotificationService notify,
        IBackgroundJobService jobs, ILogger<UploadDocumentCommandHandler> logger)
    {
        _uow = uow; _storage = storage; _notify = notify; _jobs = jobs; _logger = logger;
    }

    public async Task<Result<DocumentDto>> HandleAsync(UploadDocumentCommand command, CancellationToken ct = default)
    {
        // 🔧 (2026-09-03) ToLowerInvariant chứ không ToLower: ToLower theo culture của máy chủ,
        // và ở culture tiếng Thổ Nhĩ Kỳ 'I' hạ thành 'ı' (i không chấm) — ".PDF" sẽ không
        // còn khớp ".pdf" và mọi tệp PDF bị từ chối. So khớp đuôi tệp là so kỹ thuật, phải
        // dùng quy tắc bất biến.
        var ext = Path.GetExtension(command.FileName).ToLowerInvariant();
        // 🆕 (2026-10-07, đợt 23) Nhận thêm PPTX — slide bài giảng thường được phát ở dạng này.
        // PPTX và DOCX cùng là gói Open XML (ZIP có mục [Content_Types].xml) nên đi chung MỘT
        // phép kiểm chữ ký bên dưới; phân biệt hai loại là việc của bước rút chữ.
        var laGoiOpenXml = ext == ".docx" || ext == ".pptx";
        if (ext != ".pdf" && !laGoiOpenXml)
            return Result<DocumentDto>.Failure("Chỉ chấp nhận tệp PDF, DOCX hoặc PPTX.");
        if (command.FileSize > MaxFileBytes)
            return Result<DocumentDto>.Failure("Tệp không được vượt quá 20MB.");

        // 🆕 (2026-09-18) KIỂM CHỮ KÝ TỆP, không chỉ tin cái đuôi.
        //
        // Đuôi tệp là do người gửi đặt: đổi tên virus.exe thành bai-giang.pdf là qua được kiểm
        // tra ở trên, và tệp đó được đẩy thẳng lên Cloudinary bằng tài khoản của dự án. Bốn byte
        // đầu thì không đổi tên được: PDF luôn bắt đầu bằng "%PDF", còn DOCX là một tệp ZIP nên
        // bắt đầu bằng "PK\x03\x04".
        // 🔧 (2026-09-20, đợt 17) SIẾT phần DOCX: "PK\x03\x04" mới chỉ chứng minh đây là một
        // tệp ZIP, mà .docx, .xlsx, .jar, .apk và một thư mục nén bất kỳ đều là ZIP. Nghĩa là
        // nén mã độc lại rồi đổi tên thành bai-giang.docx vẫn qua được cửa này y như trước khi
        // có phần kiểm chữ ký — tức là lớp bảo vệ dựng ở đợt 15 chỉ chặn được đúng một nửa.
        //
        // Một tệp DOCX thật là ZIP có cấu trúc Open XML, và theo đặc tả nó BẮT BUỘC chứa một mục
        // tên "[Content_Types].xml". Tên các mục nằm dạng CHỮ THƯỜNG KHÔNG NÉN ngay trong phần đầu
        // tệp, nên tìm thấy nó không cần giải nén — quan trọng, vì giải nén dữ liệu chưa tin tưởng
        // chính là chỗ sinh ra lỗi "bom nén".
        //
        // Đọc 4096 byte thay vì 4: mục đầu tiên bắt đầu ở byte 30, nhưng có công cụ ghi
        // "_rels/.rels" trước, đẩy dấu vết cần tìm xuống sau phần nội dung đã nén của mục đó.
        // Đã thử trên tệp thật với cả hai thứ tự mục — xem tools/kiem-tra/upload_sim.py.
        var kyTu = await DocPhanDauAsync(command.FileStream, ct);
        // Phần cuối chỉ cần cho DOCX (bảng thư mục trung tâm của ZIP). PDF nhận ra bằng 4 byte
        // đầu nên không đọc thừa — mỗi lần đọc là một lần tua luồng, và luồng tải lên có thể là
        // luồng chỉ đọc một lần ở một số nguồn.
        var kyTuCuoi = laGoiOpenXml
            ? await DocPhanCuoiAsync(command.FileStream, ct)
            : Array.Empty<byte>();
        var hopLe = ext == ".pdf"
            ? LaPdf(kyTu)
            : LaDocx(kyTu, kyTuCuoi);
        if (!hopLe)
            return Result<DocumentDto>.Failure($"Nội dung tệp không phải {ext.TrimStart('.').ToUpperInvariant()} thật — hãy kiểm tra lại tệp.");

        // 🆕 (2026-12-24, đợt 63) Bom nén: chặn ở đây, trước khi tốn dung lượng kho và một lượt xử lý nền — xem OpenXmlLimits.
        if (laGoiOpenXml && OpenXmlLimits.Kiem(command.FileStream) is { } quaLon)
            return Result<DocumentDto>.Failure(quaLon);

        string fileUrl;
        try { fileUrl = await _storage.UploadAsync(command.FileStream, command.FileName, "zenith/documents/" + command.UserId, ct); }
        catch (Exception ex)
        {
            // Không ném nguyên văn lỗi của nhà cung cấp ra màn hình: thân phản hồi của Cloudinary
            // có thể chứa chi tiết tài khoản. Ghi đủ vào nhật ký máy chủ, trả câu chung cho người dùng.
            _logger.LogError(ex, "Tải tệp lên kho thất bại (user {UserId})", command.UserId);
            return Result<DocumentDto>.Failure("Không tải được tệp lên. Hãy thử lại sau ít phút.");
        }

        var doc = new Document
        {
            UserId        = command.UserId,
            Title         = ChuanHoaTieuDe(command.Title, command.FileName),
            FilePath      = fileUrl,
            FileType      = ext.TrimStart('.'),
            FileSizeBytes = command.FileSize,
            Status        = DocumentStatus.Processing
        };
        await _uow.Documents.AddAsync(doc, ct);

        // 🔧 (2026-09-18) Lưu tài liệu và nhật ký trong CÙNG một lần SaveChanges, và chỉ xếp
        // việc nền SAU khi đã lưu xong. Thứ tự cũ (lưu → xếp việc → lưu nhật ký) để lại hai
        // đường hỏng: xếp việc ném lỗi thì tài liệu nằm mãi ở trạng thái "Đang xử lý" không ai
        // chạy, còn lỗi ở lần lưu thứ hai thì tài liệu có mà nhật ký không có.
        await _uow.ActivityLogs.LogAsync(command.UserId, "UploadDoc:" + doc.Id, null, ct);
        await _uow.SaveChangesAsync(ct);

        // Enqueue job - dùng string type name tránh reference Infrastructure
        try
        {
            _jobs.EnqueueDocumentProcessing(doc.Id);
        }
        catch (Exception ex)
        {
            // Không xếp được việc nền ⇒ đánh dấu hỏng NGAY, kèm lý do đọc được. Để nguyên trạng
            // thái "Đang xử lý" là kiểu treo tệ nhất: người dùng chờ mãi một việc không tồn tại.
            doc.Status = DocumentStatus.Failed;
            doc.ErrorMessage = "Không xếp được việc xử lý nền. Hãy thử tải lên lại.";
            await _uow.Documents.UpdateAsync(doc, ct);
            await _uow.SaveChangesAsync(ct);
            _logger.LogError(ex, "Không enqueue được DocumentProcessing cho {DocId}", doc.Id);
            return Result<DocumentDto>.Failure("Không xếp được việc xử lý tài liệu. Hãy thử lại sau ít phút.");
        }

        return Result<DocumentDto>.Success(new DocumentDto
        {
            Id            = doc.Id,
            Title         = doc.Title,
            FileType      = doc.FileType,
            FileSizeBytes = doc.FileSizeBytes,
            Status        = doc.Status,
            CreatedAt     = doc.CreatedAt
        }, "Đã tải lên. Zenith đang xử lý tài liệu — bạn sẽ thấy thông báo khi xong.");
    }

    /// <summary>
    /// Số byte đầu tệp đem ra soi. Xem chỗ gọi để biết vì sao 4096 chứ không phải 4.
    /// </summary>
    /// <summary>Độ dài tối đa của cột Documents.Title (xem DocumentConfiguration: HasMaxLength(256)).</summary>
    public const int MaxTitleLength = 256;

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) Chuẩn hoá tên tài liệu trước khi lưu.
    ///
    /// Vì sao: cột Title chỉ chứa được 256 ký tự. Người dùng gõ tên dài hơn (hoặc để trống và tên
    /// tệp gốc dài hơn) thì SaveChanges ném lỗi — tệp ĐÃ lên Cloudinary nhưng tài liệu không được
    /// tạo, người học thấy trang lỗi mà không biết vì sao. Cắt bớt ở đây thì việc tải lên luôn thành
    /// công; tên dài vẫn đọc được phần đầu, và người dùng có thể đổi tên sau.
    /// Tên rỗng (chỉ có khoảng trắng) thì lấy tên tệp bỏ phần mở rộng, cuối cùng mới tới "Tài liệu".
    /// </summary>
    public static string ChuanHoaTieuDe(string? tieuDe, string? tenTep)
    {
        var ten = (tieuDe ?? string.Empty).Trim();
        if (ten.Length == 0) ten = Path.GetFileNameWithoutExtension(tenTep ?? string.Empty).Trim();
        if (ten.Length == 0) ten = "Tài liệu";
        return ten.Length <= MaxTitleLength ? ten : ten[..MaxTitleLength].TrimEnd();
    }

    /// <summary>🆕 (đợt 63) Dung lượng tệp tối đa — trang Tài liệu đọc đúng hằng này để kiểm ngay khi chọn tệp.</summary>
    public const long MaxFileBytes = 20L * 1024 * 1024;

    private const int SoByteSoi = 4096;

    /// <summary>
    /// PDF luôn mở đầu bằng "%PDF". Đây là dấu hiệu bắt buộc theo đặc tả, không phải quy ước.
    /// </summary>
    private static bool LaPdf(byte[] dau) =>
        dau.Length >= 4 && dau[0] == 0x25 && dau[1] == 0x50 && dau[2] == 0x44 && dau[3] == 0x46;

    /// <summary>
    /// DOCX = ZIP ("PK\x03\x04") CỘNG dấu vết cấu trúc Open XML.
    ///
    /// 🔧 (2026-09-28, đợt 18) CHỈ nhận "[Content_Types].xml", BỎ nhánh "word/".
    ///
    /// Đợt 17 nhận một trong hai dấu vết, với lý do "thứ tự các mục do công cụ tạo quyết định".
    /// Lượt soi độc lập chỉ ra chỗ hở còn lại: phép neo chặn được ZIP TÌNH CỜ có mục tên
    /// keywords/ hay password/, nhưng KHÔNG chặn được người CỐ Ý đặt tên mục là "word/x.exe".
    /// Chặn trùng hợp mà không chặn chủ đích thì gần như không chặn gì, vì đây là cửa kiểm an
    /// ninh — thứ duy nhất đi qua nó là tệp do người khác gửi lên.
    ///
    /// "[Content_Types].xml" thì khác hẳn: theo đặc tả Open XML nó là mục BẮT BUỘC, tên cố định,
    /// và mọi công cụ tạo .docx đều phải ghi. Đòi đúng nó vừa chặt hơn vừa không từ chối nhầm —
    /// đã thử trên tệp thật với cả ba thứ tự mục, xem tools/kiem-tra/upload_sim.py.
    ///
    /// Vẫn KHÔNG phải một phép kiểm chống được mọi thứ: ai đó nén mã độc vào một tệp .docx thật
    /// thì lọt. Điều nó bảo đảm là "tệp này đúng là một tài liệu Word", không phải "tệp này an
    /// toàn" — nói rõ để không ai tin quá vào nó.
    /// </summary>
    private static bool LaDocx(byte[] dau, byte[] cuoi)
    {
        if (dau.Length < 4) return false;
        if (!(dau[0] == 0x50 && dau[1] == 0x4B && dau[2] == 0x03 && dau[3] == 0x04)) return false;

        // 🔧 (2026-09-28, đợt 18) SOI CẢ PHẦN ĐẦU LẪN PHẦN CUỐI tệp.
        //
        // Bản đợt 17 chỉ soi 4096 byte đầu. Đo lại trên tệp dựng thật cho thấy điều đó KHÔNG
        // an toàn: nếu công cụ ghi một ảnh trước "[Content_Types].xml" — và ảnh thật nào cũng
        // lớn hơn 4KB, lại là JPEG/PNG nên không nén thêm được — thì mục bắt buộc ấy nằm ở
        // byte thứ 100.000 và phép kiểm TỪ CHỐI một tệp Word hoàn toàn hợp lệ.
        //
        // Đây là kiểu hỏng tệ hơn cả lỗ hổng đang vá: người học không tải được bài giảng của
        // mình lên, và thông báo lại nói "nội dung tệp không phải DOCX thật".
        //
        // Cứu bằng chính cấu trúc ZIP: cuối mỗi tệp ZIP có BẢNG THƯ MỤC TRUNG TÂM liệt kê tên
        // MỌI mục, bất kể chúng nằm đâu trong tệp. Soi thêm phần cuối là bao được mọi thứ tự
        // ghi, mà vẫn không phải nạp cả tệp 20MB vào bộ nhớ.
        return CoMucBatDauBang(dau, "[Content_Types].xml"u8)
               || CoTenTrongBangThuMuc(cuoi, "[Content_Types].xml"u8);
    }

    /// <summary>
    /// Có mục nào trong ZIP mà TÊN bắt đầu bằng <paramref name="tienTo"/> không? — soi theo
    /// TIÊU ĐỀ MỤC CỤC BỘ, dùng cho phần ĐẦU tệp.
    /// </summary>
    private static bool CoMucBatDauBang(byte[] khoi, ReadOnlySpan<byte> tienTo)
    {
        // 30 = kích thước tiêu đề mục cục bộ của ZIP; tên mục bắt đầu ngay sau đó.
        const int CoTieuDeMuc = 30;
        ReadOnlySpan<byte> chuKy = stackalloc byte[] { 0x50, 0x4B, 0x03, 0x04 };
        return CoTenSauChuKy(khoi, chuKy, CoTieuDeMuc, tienTo);
    }

    /// <summary>
    /// Có mục nào mang tên <paramref name="tienTo"/> trong BẢNG THƯ MỤC TRUNG TÂM không? — dùng
    /// cho phần CUỐI tệp.
    ///
    /// Bảng này nằm ở cuối mọi tệp ZIP và liệt kê tên của MỌI mục, nên nó bao được cả những mục
    /// bị đẩy ra xa phần đầu. Mỗi bản ghi mở đầu bằng chữ ký PK\x01\x02 rồi 42 byte tiêu đề,
    /// sau đó mới tới tên — khác phần đầu ở cả chữ ký lẫn độ dài tiêu đề, nên không dùng lẫn
    /// hai hàm được.
    /// </summary>
    private static bool CoTenTrongBangThuMuc(byte[] khoi, ReadOnlySpan<byte> tienTo)
    {
        // 46 = kích thước bản ghi thư mục trung tâm của ZIP; tên mục bắt đầu ngay sau đó.
        const int CoBanGhi = 46;
        ReadOnlySpan<byte> chuKy = stackalloc byte[] { 0x50, 0x4B, 0x01, 0x02 };
        return CoTenSauChuKy(khoi, chuKy, CoBanGhi, tienTo);
    }

    /// <summary>
    /// Phần chung của hai hàm trên: tìm từng chữ ký, rồi so tên nằm sau tiêu đề.
    ///
    /// Gộp lại một chỗ vì hai hàm kia chỉ khác nhau đúng hai con số — để riêng thì lần sửa sau
    /// chắc chắn sửa một chỗ và quên chỗ còn lại.
    /// </summary>
    private static bool CoTenSauChuKy(byte[] khoi, ReadOnlySpan<byte> chuKy, int coTieuDe, ReadOnlySpan<byte> tienTo)
    {
        var span = khoi.AsSpan();
        var viTri = 0;
        while (viTri + coTieuDe < span.Length)
        {
            var tim = span[viTri..].IndexOf(chuKy);
            if (tim < 0) return false;

            var dauTen = viTri + tim + coTieuDe;
            if (dauTen + tienTo.Length > span.Length) return false;
            if (span.Slice(dauTen, tienTo.Length).SequenceEqual(tienTo)) return true;

            // Tiến qua chữ ký vừa xét. Cộng 4 chứ không cộng 1: chữ ký dài 4 byte và không thể
            // lồng vào chính nó, nên nhảy qua cả cụm vừa xét là an toàn và nhanh hơn.
            viTri = viTri + tim + 4;
        }
        return false;
    }

    /// <summary>
    /// Đọc phần CUỐI tệp — nơi chứa bảng thư mục trung tâm của ZIP — rồi tua con trỏ về chỗ cũ.
    ///
    /// 64KB: bảng này chứa một bản ghi ~60–100 byte cho mỗi mục, nên 64KB bao được khoảng 600–1000
    /// mục. Một tệp .docx có hơn 600 mục là chuyện gần như không xảy ra (mỗi ảnh là một mục), và
    /// nếu có thì phép kiểm chỉ đọc được phần đuôi của bảng — vẫn còn phần đầu tệp làm đường thứ
    /// hai, nên không từ chối nhầm.
    ///
    /// Tệp ngắn hơn 64KB thì đọc từ đầu; lúc đó phần cuối trùng phần đầu, vô hại.
    /// </summary>
    private static async Task<byte[]> DocPhanCuoiAsync(Stream stream, CancellationToken ct)
    {
        const int SoByteCuoi = 64 * 1024;
        if (!stream.CanSeek) return Array.Empty<byte>();

        var viTriCu = stream.Position;
        var batDau = Math.Max(0, stream.Length - SoByteCuoi);
        stream.Position = batDau;

        var dem = new byte[(int)Math.Min(SoByteCuoi, stream.Length - batDau)];
        var doc = 0;
        while (doc < dem.Length)
        {
            var n = await stream.ReadAsync(dem.AsMemory(doc, dem.Length - doc), ct);
            if (n == 0) break;
            doc += n;
        }
        stream.Position = viTriCu;

        if (doc == dem.Length) return dem;
        var goi = new byte[doc];
        Array.Copy(dem, goi, doc);
        return goi;
    }

    /// <summary>
    /// Đọc phần ĐẦU tệp rồi TRẢ CON TRỎ VỀ CHỖ CŨ — nếu quên, phần tải lên kho sẽ bắt đầu từ
    /// giữa tệp và ghi ra một tài liệu cụt đầu mà không báo lỗi gì.
    ///
    /// Luồng không tua lại được thì trả mảng rỗng, và mảng rỗng làm mọi phép kiểm phía trên trả
    /// false ⇒ TỪ CHỐI. Đây là lựa chọn có chủ ý: không soi được thì không cho qua, chứ không
    /// phải không soi được thì cho qua.
    /// </summary>
    private static async Task<byte[]> DocPhanDauAsync(Stream stream, CancellationToken ct)
    {
        if (!stream.CanSeek) return Array.Empty<byte>();
        var viTriCu = stream.Position;
        var dem = new byte[SoByteSoi];
        var doc = 0;
        while (doc < dem.Length)
        {
            var n = await stream.ReadAsync(dem.AsMemory(doc, dem.Length - doc), ct);
            if (n == 0) break;   // hết tệp: tệp ngắn hơn 4096 byte là chuyện bình thường
            doc += n;
        }
        stream.Position = viTriCu;

        // Cắt đúng phần đọc được. Không cắt thì phần đuôi toàn số 0 vẫn nằm trong mảng — vô hại
        // với phép tìm chuỗi, nhưng làm mọi thứ về sau phải tự đoán đâu là dữ liệu thật.
        if (doc == dem.Length) return dem;
        var goi = new byte[doc];
        Array.Copy(dem, goi, doc);
        return goi;
    }
}
