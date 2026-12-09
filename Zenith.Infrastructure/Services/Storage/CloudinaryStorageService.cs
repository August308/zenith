using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.Storage;

public class CloudinaryStorageService : IStorageService
{
    // 🔧 (2026-10-29, đợt 33) Dựng client Cloudinary KHI CẦN (lần tải lên / xoá đầu tiên), không dựng trong hàm khởi tạo.
    //
    // new Cloudinary(account) NÉM ArgumentException ngay khi thiếu CloudName. Lớp này được tiêm (qua các handler) vào
    // DocumentController, QuizController, FlashcardController, ProfileController, WordShooterController… nên trước đây
    // một biến môi trường Cloudinary gõ sai trên Render là SÁU trang lỗi 500 — kể cả trang chỉ đọc danh sách, không đụng
    // tới tệp nào. CI (job docker, chạy không có khoá Cloudinary) bắt được đúng lỗi này. Nay chỉ thao tác cần Cloudinary
    // mới báo lỗi, kèm lời chỉ rõ thiếu cấu hình nào.
    private readonly Lazy<Cloudinary> _cloudinaryLuoi;
    private Cloudinary _cloudinary => _cloudinaryLuoi.Value;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<CloudinaryStorageService> _logger;
    // 🆕 (2026-09-11) Giữ riêng ba giá trị để TỰ KÝ URL tải riêng (xem TaoUrlTaiCoChuKy).
    private readonly string _cloudName, _apiKey, _apiSecret;

    public CloudinaryStorageService(IConfiguration config, IHttpClientFactory httpFactory,
        ILogger<CloudinaryStorageService> logger)
    {
        _logger = logger;
        _httpFactory = httpFactory;
        _cloudinaryLuoi = new Lazy<Cloudinary>(() =>
        {
            if (string.IsNullOrWhiteSpace(config["Cloudinary:CloudName"]))
                throw new InvalidOperationException(
                    "Chưa cấu hình Cloudinary:CloudName (trên Render: biến Cloudinary__CloudName) — không tải/xoá tệp được.");
            var account = new Account(
                config["Cloudinary:CloudName"],
                config["Cloudinary:ApiKey"],
                config["Cloudinary:ApiSecret"]);
            return new Cloudinary(account) { Api = { Secure = true } };
        });
        _cloudName = config["Cloudinary:CloudName"] ?? "";
        _apiKey = config["Cloudinary:ApiKey"] ?? "";
        _apiSecret = config["Cloudinary:ApiSecret"] ?? "";
    }

    public async Task<string> UploadAsync(Stream stream, string fileName, string folder, CancellationToken ct = default)
    {
        var uploadParams = new RawUploadParams
        {
            File     = new FileDescription(fileName, stream),
            Folder   = folder,
            PublicId = TaoPublicId(fileName),   // 🔧 (2026-12-09, đợt 50) không dán thẳng tên tệp — xem TaoPublicId
        };

        // 🔧 (2026-09-04) ĐỔI TỪ Task.Run(() => Upload(...)) SANG UploadAsync THẬT.
        //
        // VÌ SAO PHẢI ĐỔI: Task.Run chỉ ĐẨY lời gọi chặn sang một luồng thread-pool chứ không
        // làm nó hết chặn. Luồng đó nằm im suốt thời gian tải file lên Cloudinary (vài giây
        // với PDF giáo trình vài chục MB). Thread-pool của ASP.NET Core cũng chính là nơi phục
        // vụ mọi request khác, và nó chỉ nới thêm luồng rất chậm — nên vài người upload cùng
        // lúc là toàn site chậm theo, kể cả trang không liên quan. Ngoài ra `ct` truyền cho
        // Task.Run chỉ huỷ được công việc KHI CÒN XẾP HÀNG; khi lời gọi đã chạy thì token vô
        // nghĩa, người dùng bấm huỷ mà file vẫn tiếp tục lên.
        //
        // CHỮ KÝ ĐÃ ĐỐI CHIẾU với mã nguồn CloudinaryDotNet 1.27.0 (ICloudinaryUploadApi.cs):
        //   Task<RawUploadResult> UploadAsync(RawUploadParams parameters,
        //                                     string type = "auto",
        //                                     CancellationToken? cancellationToken = null);
        // Giữ nguyên `type` mặc định "auto" đúng như bản đồng bộ Upload(parameters) đang dùng,
        // để hành vi không đổi ngoài chuyện hết chặn luồng.
        var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken: ct);

        if (result.Error != null)
            throw new Exception("Cloudinary error: " + result.Error.Message);

        // 🔧 (2026-09-03) SecureUrl có thể null ngay cả khi Error == null (phản hồi bất
        // thường, tài khoản bị hạn chế). Không kiểm thì NullReferenceException nổ ở đây, sau
        // khi file ĐÃ lên Cloudinary — người dùng thấy "tải lên thất bại" mà file vẫn nằm đó,
        // thành rác không ai dọn. Báo lỗi tường minh thì ít nhất log nói đúng chuyện gì xảy ra.
        if (result.SecureUrl == null)
            throw new Exception("Cloudinary không trả về SecureUrl dù không báo lỗi");

        return result.SecureUrl.ToString();
    }

    /// <summary>Độ dài tối đa phần lấy từ tên tệp trong public id (Cloudinary cho cả đường dẫn tối đa 255 ký tự).</summary>
    public const int MaxTenTrongPublicId = 80;

    /// <summary>
    /// 🆕 (2026-12-09, đợt 50) Public id cho tệp tải lên: phần tên tệp đã lọc ký tự + "_" + Guid.
    ///
    /// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bản cũ dán NGUYÊN tên tệp vào public id. Tài liệu Upload API của Cloudinary ghi public id không được chứa
    /// ? &amp; # \ % &lt; &gt; + và không được bắt đầu hay kết thúc bằng dấu cách — nên "Lập trình C#.pdf", "Hỏi &amp; đáp.pdf",
    /// "Chương 1+2.docx" bị Cloudinary từ chối, người học chỉ thấy "Không tải được tệp lên. Hãy thử lại sau ít phút" và
    /// thử lại bao nhiêu lần cũng vậy. Tên quá dài còn vượt trần 255 ký tự của cả đường dẫn.
    ///
    /// Cách lọc: giữ chữ cái (mọi ngôn ngữ — tên tiếng Việt vẫn đọc được trong kho Cloudinary) và chữ số, cùng "-" và
    /// "_"; mọi ký tự khác (dấu cách, dấu câu, ký tự cấm) gộp thành MỘT dấu "-". Chuẩn hoá về dạng dựng sẵn (NFC) trước,
    /// vì tên tệp từ macOS là dạng tổ hợp (NFD): dấu thanh khi đó là ký tự riêng, không phải chữ cái, và sẽ bị cắt mất.
    /// Guid ở đuôi giữ public id duy nhất như cũ; tên tệp GỐC vẫn đi kèm FileDescription và tiêu đề tài liệu không đổi.
    /// </summary>
    public static string TaoPublicId(string? fileName)
    {
        var goc = Path.GetFileNameWithoutExtension(fileName ?? string.Empty)
            .Normalize(System.Text.NormalizationForm.FormC);
        var sb = new System.Text.StringBuilder(goc.Length);
        foreach (var c in goc)
        {
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var ten = sb.ToString().Trim('-', '_');
        if (ten.Length > MaxTenTrongPublicId) ten = ten[..MaxTenTrongPublicId].TrimEnd('-', '_');
        if (ten.Length == 0) ten = "tep";
        return ten + "_" + Guid.NewGuid().ToString("N");
    }

    public async Task DeleteAsync(string publicId, CancellationToken ct = default)
    {
        // 🔧 (2026-09-04) DestroyAsync KHÔNG nhận CancellationToken — chữ ký thật ở 1.27.0 là
        //   Task<DeletionResult> DestroyAsync(DeletionParams parameters);
        // nên kiểm token thủ công NGAY TRƯỚC khi gọi. Đây là điểm huỷ duy nhất có thể có; một
        // khi request đã bay đi thì Cloudinary vẫn xoá, và điều đó chấp nhận được vì hàm này
        // chỉ được gọi ở đường dọn rác (xoá tài liệu, dọn dở dang của DocumentProcessingJob) —
        // huỷ giữa chừng mà file đã xoá thì cũng là kết quả mong muốn.
        ct.ThrowIfCancellationRequested();
        var result = await _cloudinary.DestroyAsync(
            new DeletionParams(publicId) { ResourceType = ResourceType.Raw });
        if (result.Error != null)
            _logger.LogWarning("Cloudinary delete error: {E}", result.Error.Message);
    }

    public async Task<Stream> DownloadAsync(string url, CancellationToken ct = default)
    {
        // 🔧 (2026-09-03) IHttpClientFactory thay cho `new HttpClient()`.
        //
        // `using var http = new HttpClient()` là lỗi kinh điển: dispose đóng HttpClient nhưng
        // socket bên dưới ở lại trạng thái TIME_WAIT khoảng 4 phút. Hàm này được gọi HAI LẦN
        // cho mỗi tài liệu (một lần rút chữ, một lần rút hình — xem DocumentProcessingJob),
        // nên chỉ cần vài chục tài liệu liên tiếp là cạn cổng ephemeral và mọi kết nối ra
        // ngoài của cả tiến trình bắt đầu hỏng — kể cả gọi AI, không liên quan gì tới upload.
        // Nó cũng không nhận ra DNS đổi. Dự án đã đăng ký IHttpClientFactory sẵn cho hai
        // service khác; đây là chỗ duy nhất còn sót.
        //
        // KHÔNG bọc `using` quanh client lấy từ factory: vòng đời handler do factory quản lý,
        // dispose client chỉ trả lại vỏ, và bọc using ở đây dễ khiến người đọc sau tưởng phải
        // tự dọn.
        var http = _httpFactory.CreateClient();

        // 🔧 (2026-09-11) KHÔNG DÙNG GetByteArrayAsync THẲNG NỮA — PDF bị Cloudinary trả 401.
        //
        // Lỗi thật trên máy August (11/09): mọi PDF tải lên đều "Lỗi", log ghi
        //   GET https://res.cloudinary.com/.../raw/upload/....pdf → 401 (Unauthorized)
        // Cloudinary MẶC ĐỊNH CHẶN giao tệp PDF và ZIP qua đường dẫn công khai với tài khoản miễn
        // phí (chống dùng Cloudinary làm nơi phát tán tệp độc hại). Tải LÊN vẫn thành công, chỉ
        // tải VỀ bị chặn — nên bước upload báo xong, rồi job xử lý nền mới hỏng. DOCX không bị
        // chặn, đó là lý do tài liệu .docx vẫn "Sẵn sàng" còn .pdf thì "Lỗi".
        //
        // Cách sửa: thử đường công khai trước (nhanh, không tốn lượt API); nếu bị 401/403 thì tải
        // lại qua URL TẢI RIÊNG CÓ CHỮ KÝ của Admin API (api.cloudinary.com/.../download?signature=…).
        // Đường này ký bằng ApiSecret nên không phụ thuộc cài đặt "Allow delivery of PDF". Đã cân
        // nhắc: (a) bảo người dùng bật cài đặt đó trong trang quản trị Cloudinary — được, nhưng mọi
        // máy cài mới lại hỏng y hệt và hội đồng chấm chạy thử là thấy "Lỗi" ngay; (b) upload với
        // type "private"/"authenticated" — phải đổi cả dữ liệu cũ đã lưu. Tải có chữ ký là cách
        // duy nhất sửa được cả tệp CŨ lẫn tệp mới mà không đụng dữ liệu.
        using (var res = await http.GetAsync(url, ct))
        {
            if (res.IsSuccessStatusCode)
                return new MemoryStream(await res.Content.ReadAsByteArrayAsync(ct));

            if (res.StatusCode is not (System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden))
                res.EnsureSuccessStatusCode();   // lỗi khác (404, 5xx) ⇒ ném như cũ, không che giấu
        }

        var publicId = LayPublicIdTuUrl(url)
            ?? throw new InvalidOperationException("Không rút được public id Cloudinary từ đường dẫn: " + url);
        var urlKy = TaoUrlTaiCoChuKy(publicId, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        _logger.LogInformation("Cloudinary chặn tải công khai ({Id}) — chuyển sang URL tải có chữ ký", publicId);

        var bytes = await http.GetByteArrayAsync(urlKy, ct);
        return new MemoryStream(bytes);
    }

    /// <summary>
    /// URL tải riêng của Admin API cho tài nguyên RAW, ký theo đúng quy tắc chữ ký của Cloudinary:
    ///   signature = SHA1( "public_id=…&amp;timestamp=…&amp;type=upload" + ApiSecret )
    /// (tham số xếp theo bảng chữ cái, KHÔNG gồm api_key/resource_type).
    ///
    /// Tự ký thay vì gọi Cloudinary.DownloadPrivate của SDK: hộp cát phát triển không có NuGet
    /// để kiểm chữ ký hàm đó ở bản 1.27.0, gọi sai tham số là lỗi biên dịch trên máy thật. Quy
    /// tắc ký thì cố định và có tài liệu công khai — viết tay 10 dòng chắc chắn hơn đoán API.
    /// </summary>
    private string TaoUrlTaiCoChuKy(string publicId, long timestamp)
    {
        var chuoiKy = $"public_id={publicId}&timestamp={timestamp}&type=upload{_apiSecret}";
        var hash = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(chuoiKy));
        var chuKy = Convert.ToHexString(hash).ToLowerInvariant();
        return $"https://api.cloudinary.com/v1_1/{_cloudName}/raw/download"
             + $"?public_id={Uri.EscapeDataString(publicId)}&timestamp={timestamp}&type=upload"
             + $"&api_key={Uri.EscapeDataString(_apiKey)}&signature={chuKy}";
    }

    /// <summary>
    /// Rút public id từ secure URL mà UploadAsync đã lưu, dạng
    ///   https://res.cloudinary.com/{cloud}/raw/upload/v1789140835/zenith/documents/{user}/ten_guid.pdf
    /// ⇒ "zenith/documents/{user}/ten_guid.pdf". Với tài nguyên RAW, đuôi tệp LÀ MỘT PHẦN của
    /// public id (khác ảnh), nên giữ nguyên ".pdf". Phần "v123/" là số phiên bản, không thuộc id.
    /// Phải giải mã %2B, %20… vì Cloudinary ký trên id gốc, không phải id đã mã hoá URL.
    /// </summary>
    internal static string? LayPublicIdTuUrl(string url)
    {
        const string moc = "/upload/";
        var i = url.IndexOf(moc, StringComparison.Ordinal);
        if (i < 0) return null;
        var duoi = url[(i + moc.Length)..];
        var q = duoi.IndexOf('?'); if (q >= 0) duoi = duoi[..q];
        var gach = duoi.IndexOf('/');
        if (gach > 1 && duoi[0] == 'v' && duoi[1..gach].All(char.IsDigit)) duoi = duoi[(gach + 1)..];
        return string.IsNullOrEmpty(duoi) ? null : Uri.UnescapeDataString(duoi);
    }
}
