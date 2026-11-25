using Microsoft.Extensions.Logging;
using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.WordShooter.Commands;

public class GenerateWordPackCommand { public Guid UserId { get; set; } public GenerateWordPackDto Dto { get; set; } = null!; }

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Sinh một BỘ THẺ game Bắn Chữ từ tài liệu.
///
/// ━━ VÌ SAO LƯU BỘ LẠI, KHÔNG SINH MỖI VÁN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sinh mỗi lần vào game thì: tốn token mỗi ván, người học chờ 5–10 giây trước mỗi ván, và tệ
/// nhất là mỗi ván một bộ khác nhau nên KHÔNG ĐO ĐƯỢC tiến bộ. Bộ thẻ ổn định là điều kiện để
/// so được ván này với ván trước — thứ duy nhất biện minh cho việc có game trong hệ thống học tập.
/// </summary>
public class GenerateWordPackCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly IStorageService _storage;
    private readonly IDocumentTextExtractor _extractor;

    // 🔧 (2026-11-23, đợt 43) Ghi lỗi dịch vụ ngoài vào nhật ký thay vì dán ex.Message lên màn hình (xem ThongBaoAi).
    // Tuỳ chọn để các test dựng handler bằng tay không phải đổi.
    private readonly ILogger<GenerateWordPackCommandHandler>? _logger;

    public GenerateWordPackCommandHandler(
        IUnitOfWork uow, IAiService ai, IStorageService storage, IDocumentTextExtractor extractor,
        ILogger<GenerateWordPackCommandHandler>? logger = null)
    { _uow = uow; _ai = ai; _storage = storage; _extractor = extractor; _logger = logger; }

    /// <summary>Khớp cột nvarchar(200) của WordPacks.Name.</summary>
    public const int MaxNameChars = 200;

    /// <summary>Khớp cột nvarchar(500) của WordPacks.Request.</summary>
    public const int MaxRequestChars = 500;

    public async Task<Result<WordPackDto>> HandleAsync(GenerateWordPackCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;

        var doc = await _uow.Documents.GetWithChunksAsync(dto.DocumentId, ct);
        if (doc == null || !await CourseRules.CanReadDocumentAsync(_uow, doc, command.UserId, ct))
            return Result<WordPackDto>.NotFound("Tài liệu không tồn tại");

        // ♻️ Cùng cách lấy nội dung với GenerateQuizCommand và GenerateFlashcardsCommand: ưu tiên
        // DocumentChunk đã đánh chỉ mục (chữ sạch) và LẤY MẪU RẢI ĐỀU, thay vì nối tất cả rồi để
        // tầng AI cắt 6000 ký tự đầu — cách cũ khiến bộ thẻ chỉ lấy từ hai trang đầu tài liệu.
        string content;
        if (doc.Chunks.Any())
        {
            content = Zenith.Application.Features.Documents.DocumentSampler.Sample(
                doc.Chunks.OrderBy(c => c.ChunkIndex).Select(c => c.Content).ToList());
        }
        else
        {
            try
            {
                using var stream = await _storage.DownloadAsync(doc.FilePath, ct);
                content = await _extractor.ExtractTextAsync(stream, doc.FileType, ct);
                if (content.Length < 50) content = doc.Summary ?? doc.Title;
            }
            catch { content = doc.Summary ?? doc.Title; }
        }

        // Kẹp số thẻ vào khoảng chơi được. Không tin con số từ client: gửi Count = 100000 thì
        // prompt phình lên và AI trả về rác, còn Count = 0 thì bộ rỗng mà không lỗi nào nổ ra.
        var soThe = Math.Clamp(dto.Count, WordShooterRules.MinCardsToPlay, WordShooterRules.MaxCardsPerPack);

        // 🔧 (lượt soi thứ tư, vòng hai) Kẹp yêu cầu NGAY ĐÂY, trước khi nó đi vào prompt.
        //
        // Bản trước chỉ kẹp bản LƯU, còn lời gọi AI vẫn nhận nguyên văn — một POST tự dựng với
        // Request dài 1 MB làm prompt phình ra và tốn token thật, đúng loại lý do đã viện ra để thêm
        // phép kẹp. Dùng MỘT biến cho cả hai chỗ thì không thể lệch nữa.
        var yeuCau = string.IsNullOrWhiteSpace(dto.Request) ? null : dto.Request.Trim();
        if (yeuCau != null && yeuCau.Length > MaxRequestChars) yeuCau = yeuCau[..MaxRequestChars];

        string json;
        try
        {
            // ct truyền theo TÊN: chữ ký có `request` chen vào trước ct, và truyền theo vị trí thì
            // CancellationToken lặng lẽ rơi vào tham số request. Cùng loại bẫy đã ghi ở
            // GenerateQuizCommand — ở đó nó từng xảy ra thật.
            json = await _ai.GenerateWordPackJsonAsync(content, soThe, yeuCau, ct: ct);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateWordPackCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<WordPackDto>.Failure(ThongBaoAi.KhongGoiDuoc("tạo bộ thẻ"));
        }

        // ── Đọc JSON: mọi trường đều phải chịu được chuyện THIẾU ────────────────────────────
        var tho = new List<(string? Prompt, string? Answer, string? Hint)>();
        try
        {
            using var parsed = JsonDocument.Parse(json);
            if (parsed.RootElement.ValueKind != JsonValueKind.Array)
                return Result<WordPackDto>.Failure("AI trả về dữ liệu không đúng dạng, bạn thử lại giúp mình nhé.");

            foreach (var item in parsed.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                // TryGetProperty cho CẢ prompt và answer, dù cả hai đều bắt buộc: GetProperty ném
                // KeyNotFoundException nếu thiếu, và một thẻ thiếu trường sẽ làm hỏng CẢ bộ thay
                // vì chỉ mất đúng thẻ đó. Bộ lọc bên dưới tự loại thẻ rỗng.
                var p = item.TryGetProperty("prompt", out var pe) && pe.ValueKind == JsonValueKind.String
                    ? pe.GetString() : null;
                var a = item.TryGetProperty("answer", out var ae) && ae.ValueKind == JsonValueKind.String
                    ? ae.GetString() : null;
                var h = item.TryGetProperty("hint", out var he) && he.ValueKind == JsonValueKind.String
                    ? he.GetString() : null;

                tho.Add((p, a, h));
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateWordPackCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<WordPackDto>.Failure(ThongBaoAi.KhongDocDuoc("bộ thẻ"));
        }

        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) TRUYỀN soThe làm trần.
        //
        // Bản đầu gọi Filter(tho) và để mặc định MaxCardsPerPack = 60. Hậu quả: con số người dùng
        // nhập KHÔNG có tác dụng gì ngoài việc nhân 1,5 cho prompt — chọn 8 thẻ thì được bộ 11 thẻ
        // (AI xin 12, lọc còn 11). Và tham số maxCards của Filter — có chú thích riêng, có test —
        // thực tế không nơi nào dùng.
        var loc = WordPackExtraction.Filter(tho, soThe);

        if (loc.Cards.Count < WordShooterRules.MinCardsToPlay)
        {
            // Nói RÕ vì sao ít, kèm số liệu. "Không tạo được bộ thẻ" chung chung sẽ khiến người
            // học bấm lại nhiều lần — mỗi lần một lượt gọi AI có tiền — cho một chuyện mà nguyên
            // nhân nằm ở tài liệu chứ không ở lần gọi.
            var giaiThich = MoTaLyDoLoai(loc);
            return Result<WordPackDto>.Failure(
                $"Tài liệu này chỉ trích được {loc.Cards.Count} thẻ chơi được trên {loc.RawCount} khái niệm " +
                $"(cần ít nhất {WordShooterRules.MinCardsToPlay}). {giaiThich} " +
                "Bạn thử chọn tài liệu có nhiều thuật ngữ ngắn hơn, hoặc ghi rõ yêu cầu ở ô bên cạnh.");
        }

        // 🔧 (lượt soi thứ tư) KẸP ĐỘ DÀI trước khi ghi. maxlength trong HTML không phải phép chặn:
        // một POST tự dựng không đi qua nó. Và Name mặc định là doc.Title, mà Document.Title cho tới
        // 256 ký tự trong khi cột WordPacks.Name chỉ 200 — tài liệu tên dài làm SaveChangesAsync ném
        // "String or binary data would be truncated", SAU KHI đã tốn một lần gọi AI có tiền.
        var ten = string.IsNullOrWhiteSpace(dto.Name) ? doc.Title : dto.Name.Trim();
        if (ten.Length > MaxNameChars) ten = ten[..MaxNameChars];

        var pack = new WordPack
        {
            UserId = command.UserId,
            DocumentId = doc.Id,
            Name = ten,
            Request = yeuCau,   // cùng biến đã gửi cho AI — xem chú thích ở chỗ kẹp
            RawCount = loc.RawCount,
            IsActive = true
        };

        var thuTu = 0;
        foreach (var c in loc.Cards)
        {
            pack.Items.Add(new WordPackItem
            {
                WordPackId = pack.Id,
                Prompt = c.Prompt,
                Answer = c.Answer,
                Hint = c.Hint,
                OrderIndex = thuTu++
            });
        }

        await _uow.WordPacks.AddAsync(pack, ct);
        try
        {
            await _uow.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Mọi phép kẹp độ dài ở trên đã lo phần lỗi biết trước; khối này lo phần KHÔNG biết
            // trước. Để ném ra thì người dùng nhận trang 500 và mất luôn lượt gọi AI vừa trả tiền —
            // báo lỗi có chữ thì họ còn biết là thử lại được.
            _uow.ClearTracking();
            _logger?.LogWarning(ex, "GenerateWordPackCommandHandler: không lưu được bộ thẻ");
            return Result<WordPackDto>.Failure("Chưa lưu được bộ thẻ — thử lại sau ít phút.");
        }

        await _uow.ActivityLogs.LogAsync(command.UserId, "GenerateWordPack:" + pack.Id,
            $"{loc.Cards.Count}/{loc.RawCount} thẻ", ct);
        await _uow.SaveChangesAsync(ct);

        return Result<WordPackDto>.Success(new WordPackDto
        {
            Id = pack.Id,
            Name = pack.Name,
            Request = pack.Request,
            DocumentId = doc.Id,
            DocumentTitle = doc.Title,
            // Mọi thẻ vừa lưu đều đã qua bộ lọc nên Items.Count == số thẻ chơi được; vẫn gọi
            // IsPlayable cho khớp định nghĩa của trường (xem WordPackDto.ItemCount), để hai đường
            // dựng DTO không lệch nghĩa nếu bộ lọc và luật chơi tách nhau về sau.
            ItemCount = pack.Items.Count(i => WordShooterRules.IsPlayable(i.Prompt, i.Answer)),
            RawCount = pack.RawCount,
            CreatedAt = pack.CreatedAt,
            PlayCount = 0
        });
    }

    /// <summary>
    /// Câu giải thích vì sao nhiều thẻ bị loại, lấy lý do ĐÔNG NHẤT.
    ///
    /// Chỉ nêu MỘT lý do chứ không liệt kê cả bốn: người đang muốn chơi game không đọc một đoạn
    /// phân tích, họ cần biết phải làm gì khác đi.
    /// </summary>
    private static string MoTaLyDoLoai(WordPackExtraction.Result loc)
    {
        if (loc.Rejected.Count == 0) return string.Empty;

        var nhieuNhat = loc.Rejected.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First();
        var n = nhieuNhat.Value;

        return nhieuNhat.Key switch
        {
            WordPackExtraction.LyDoLoai.DapAnQuaDai =>
                $"Phần lớn bị loại ({n} thẻ) vì đáp án dài hơn {WordShooterRules.MaxAnswerChars} ký tự — gõ không kịp lúc chữ đang rơi.",

            // 🔧 (lượt soi thứ tư, vòng hai) Nhánh này TỪNG THIẾU, nên lý do "gợi nhắc quá dài" rơi
            // vào nhánh mặc định và báo "thiếu nội dung" — đúng thứ mà việc tách lý do riêng vừa làm
            // để tránh: người dùng được bảo đi đổi tài liệu, trong khi việc cần làm là ghi rõ yêu cầu
            // cho AI. Bộ lọc có test riêng nhưng test đó không chạm hàm mô tả này.
            WordPackExtraction.LyDoLoai.GoiNhacQuaDai =>
                $"{n} thẻ bị loại vì gợi nhắc dài hơn {WordShooterRules.MaxPromptChars} ký tự — bạn ghi thêm \"gợi nhắc ngắn gọn trong một dòng\" vào ô yêu cầu giúp mình nhé.",
            WordPackExtraction.LyDoLoai.GoiNhacChuaDapAn =>
                $"{n} thẻ bị loại vì gợi nhắc chứa sẵn đáp án, đọc là biết phải gõ gì nên không còn gì để nhớ.",
            WordPackExtraction.LyDoLoai.TrungDapAn =>
                $"{n} thẻ bị loại vì trùng đáp án với thẻ khác.",
            _ => $"{n} thẻ bị loại vì thiếu nội dung."
        };
    }
}
