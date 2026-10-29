using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.WordShooter.Commands;

public class ReviewMissedCardsCommand
{
    public Guid UserId { get; set; }
    public ReviewMissedDto Dto { get; set; } = null!;
}

/// <summary>
/// 🆕 (2026-09-29, đợt 20) ĐƯA những thẻ bắn trượt vào LỊCH ÔN FSRS.
///
/// ━━ ĐÂY LÀ TÍNH NĂNG QUAN TRỌNG NHẤT CỦA CẢ GAME ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không có đường này thì game chỉ là giải trí bên lề: chơi xong, biết mình sai chỗ nào, rồi
/// quên. Có đường này thì chơi game trở thành một KÊNH THU THẬP DỮ LIỆU ÔN TẬP của cùng một hệ
/// thống — thẻ trượt chảy vào đúng bộ lập lịch mà flashcard đang dùng.
///
/// ━━ VÌ SAO KHÔNG DỰNG DANH SÁCH "TỪ CẦN ÔN" RIÊNG CỦA GAME ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đó là phương án đầu tiên nghĩ ra, và nó sai. Zenith sẽ có HAI hệ thống ôn tập song song:
/// FSRS cho flashcard, và một danh sách riêng cho game. Chúng lệch nhau trong vòng một tuần sử
/// dụng — cùng một khái niệm, flashcard bảo "đã vững", game bảo "còn sai" — và không có cách nào
/// biết bên nào đúng. Đúng loại lỗi lệch số đã phải sửa ở AccuracyPercent đợt 19.
///
/// Nên: người dùng vẫn thấy đúng thứ họ mong đợi (danh sách thẻ trượt, tự chọn thẻ nào ôn lại),
/// nhưng bên dưới chỉ có MỘT nguồn sự thật là bảng Flashcards.
///
/// ━━ VÌ SAO GỌI LẠI RateFlashcardCommandHandler, KHÔNG TỰ TÍNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Áp một lần ôn thất bại lên thẻ là 9 dòng gán trạng thái FSRS cộng phần quy đổi thẻ SM-2 cũ và
/// phần tham số cá nhân hoá. Chép lại 9 dòng đó ở đây là tạo nơi thứ hai cùng một luật, và lần
/// tới ai sửa FsrsScheduler sẽ sửa một nơi. Cùng lập luận mà
/// CreateFlashcardsFromMistakesCommandHandler dùng lại GetQuizAttemptQueryHandler.
/// </summary>
public class ReviewMissedCardsCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly RateFlashcardCommandHandler _rate;

    public ReviewMissedCardsCommandHandler(IUnitOfWork uow, RateFlashcardCommandHandler rate)
    { _uow = uow; _rate = rate; }

    /// <summary>
    /// Trần số thẻ xử lý một lần. Một ván nhiều nhất 20 thẻ nên 20 là đủ; con số này chỉ để chặn
    /// lời gọi giả nhồi 10.000 Id, vì mỗi thẻ là một lượt gọi FSRS kèm ghi cơ sở dữ liệu.
    /// </summary>
    public const int MaxMotLan = 20;

    /// <summary>
    /// Ghi một mặt thẻ vào bảng tra, bỏ qua mặt quá ngắn.
    ///
    /// Ngưỡng 3 ký tự giống WordShooterKnowledge: mặt flashcard ngắn hơn thế gần như luôn là rác, và
    /// đưa vào bảng tra thì mọi thẻ game có đáp án một ký tự sẽ khớp bừa vào nó.
    /// TryAdd chứ không gán: thẻ ĐẦU TIÊN gặp được giữ, nên thẻ cũ hơn không bị thẻ mới ghi đè.
    /// </summary>
    /// <returns>
    /// Khoá đã chuẩn hoá nếu mặt này ĐỦ ĐIỀU KIỆN vào bảng tra, null nếu quá ngắn.
    ///
    /// 🔧 (lượt soi thứ tư, vòng hai) Trả về khoá chứ không phải void: cổng chống trùng `vuaTao`
    /// phải nhận ĐÚNG những khoá đã vào bảng. Bản trước thêm cả khoá dưới 3 ký tự vào `vuaTao` dù
    /// `Ghi` đã bỏ chúng — nên hai thẻ trượt cùng đáp án ngắn (ví dụ "AI") thì thẻ thứ hai bị cổng
    /// chặn oan: không tạo, không đánh dấu, không đếm, không thông báo gì. Người dùng tick 2 thẻ
    /// nhận về 1, đúng loại lệch số mà cổng này sinh ra để chặn.
    /// </returns>
    private static string? Ghi(Dictionary<string, Flashcard> bang, string? mat, Flashcard card)
    {
        var khoa = WordShooterRules.Normalize(mat);
        if (khoa.Length < 3) return null;
        bang.TryAdd(khoa, card);
        return khoa;
    }

    public async Task<Result<int>> HandleAsync(ReviewMissedCardsCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;

        var run = await _uow.WordShooterRuns.GetByIdAsync(dto.RunId, ct);
        if (run == null || run.UserId != command.UserId)
            return Result<int>.NotFound("Ván chơi không tồn tại");

        // ── Nội dung thẻ lấy từ MissedJson của VÁN, không lấy từ bộ thẻ ──────────────────────
        //
        // Vì sao: 🔧 (lượt soi thứ tư) lý do ghi ở bản đầu — "bộ có thể đã bị ẩn hoặc sinh lại" —
        // KHÔNG đúng: ẩn bộ không làm thẻ mất, và sinh lại tạo bộ mới chứ không xoá bộ cũ. Ca thật
        // duy nhất làm thẻ mất là xoá CỨNG bộ, mà đường Hide cố ý không làm.
        //
        // Lý do thật quan trọng hơn: đây chính là PHÉP KIỂM QUYỀN. Người dùng chỉ ôn được thẻ mà
        // chính ván của họ ghi là trượt. Tra thẳng theo ItemIds trong bộ thẻ thì một lời gọi giả
        // nhồi Id bất kỳ vào là ôn được thẻ họ chưa từng chơi.
        // (Và MissedJson vẫn chép sẵn prompt/answer để màn kết thúc ván cũ hiện được nội dung kể cả
        // khi bộ đã bị xoá cứng — xem entity WordShooterRun.)
        //
        // Cũng là phép KIỂM QUYỀN: người dùng chỉ ôn được thẻ mà chính ván của họ ghi là trượt.
        // Nếu tra thẳng theo ItemIds trong bộ thẻ thì một lời gọi giả có thể nhồi Id bất kỳ.
        List<MissedCardDto> truot;
        try
        {
            truot = string.IsNullOrWhiteSpace(run.MissedJson)
                ? new List<MissedCardDto>()
                : JsonSerializer.Deserialize<List<MissedCardDto>>(run.MissedJson) ?? new List<MissedCardDto>();
        }
        catch
        {
            // JSON hỏng thì coi như không có thẻ trượt, KHÔNG ném: người dùng chỉ mất một cú bấm
            // tiện lợi, còn ném thì màn hình kết thúc ván trả 500 và họ mất cả kết quả ván.
            truot = new List<MissedCardDto>();
        }

        if (truot.Count == 0)
            return Result<int>.Success(0, "Ván này không có thẻ nào bắn trượt.");

        // ItemIds có thể null: body thiếu trường thì System.Text.Json để nguyên null, và controller
        // không phải [ApiController] nên không có phép kiểm mô hình nào chặn trước.
        var chon = (dto.ItemIds ?? new List<Guid>()).Distinct().ToHashSet();
        var canOn = truot.Where(t => chon.Contains(t.ItemId)).Take(MaxMotLan).ToList();

        if (canOn.Count == 0)
            return Result<int>.Success(0, "Bạn chưa chọn thẻ nào để ôn lại.");

        // ── Thẻ nào đã có flashcard, thẻ nào phải tạo mới ───────────────────────────────────
        // GetByUserIdAsync (đầy đủ, CÓ theo dõi) chứ không phép đọc hẹp GetMasteredTextAsync như
        // đường dựng ván: ở đây cần THỰC THỂ — thẻ khớp sẽ được _rate cập nhật trạng thái FSRS, và
        // một bản chiếu chỉ có hai cột chữ thì không ghi lại được. Cũng cần CẢ bộ chứ không chỉ phần
        // đã vững: thẻ đang học dở cũng phải ghép được để khỏi tạo thêm bản trùng.
        var daCo = await _uow.Flashcards.GetByUserIdAsync(command.UserId, null, ct);

        // ── Bảng tra: CẢ HAI MẶT của mỗi flashcard ──────────────────────────────────────────
        //
        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Bản đầu chỉ tra mặt TRƯỚC, và điều đó làm nhánh
        // "đánh dấu quên" gần như chết.
        //
        // Lý do: dự án có HAI quy ước mặt thẻ, cả hai đều đang dùng.
        //   • GenerateFlashcardsJsonAsync xin "thuật ngữ – định nghĩa" ⇒ Front = THUẬT NGỮ.
        //   • MistakeFlashcards (câu sai → thẻ) đặt Front = CÂU HỎI, Back = ĐÁP ÁN.
        // Thẻ game thì Prompt = lời mô tả, Answer = thuật ngữ ngắn. Nên một thẻ game trượt có thể
        // ứng với flashcard cũ theo CẢ HAI chiều: Answer khớp Front (thẻ sinh từ tài liệu), hoặc
        // Prompt khớp Front (thẻ do chính game tạo ở ván trước).
        //
        // Chỉ tra một mặt thì thẻ sinh từ tài liệu KHÔNG BAO GIỜ khớp ⇒ luôn rơi vào nhánh tạo mới
        // ⇒ bộ flashcard nhân đôi khái niệm theo hai chiều, và tuyên bố "chỉ có MỘT nguồn sự thật"
        // ở đầu lớp này bị phá. WordShooterKnowledge.BuildKnownSet nạp cả hai mặt đúng vì lý do
        // này — đường ôn lại phải nhất quán với nó.
        var theoNoiDung = new Dictionary<string, Flashcard>(StringComparer.Ordinal);
        foreach (var c in daCo)
        {
            Ghi(theoNoiDung, c.Front, c);
            Ghi(theoNoiDung, c.Back, c);
        }

        var soTao = 0;
        var soDanhDauQuen = 0;
        var pack = await _uow.WordPacks.GetByIdAsync(run.WordPackId, ct);

        // ── A2: tài liệu nguồn có thể ĐÃ BỊ XOÁ ────────────────────────────────────────────
        //
        // 🔧 (lượt soi thứ tư) Bảng WordPacks.DocumentId KHÔNG có khoá ngoại (cố ý — bộ thẻ sống
        // độc lập với tài liệu), nhưng Flashcards.DocumentId thì CÓ
        // (FK_Flashcards_Documents_DocumentId từ migration đầu). Nên chép thẳng
        // pack.DocumentId sang thẻ mới là đường vỡ: người học tạo bộ từ tài liệu X, xoá X, chơi,
        // bấm "ôn lại" ⇒ SaveChangesAsync ném DbUpdateException ⇒ endpoint JSON trả 500 và họ mất
        // cả cú bấm lẫn kết quả ván.
        //
        // Kiểm tài liệu còn tồn tại; không còn thì thẻ vẫn tạo được, chỉ là không thuộc nhóm tài
        // liệu nào — mất một tiện lợi nhỏ, còn hơn mất cả tính năng.
        Guid? docId = null;
        if (pack?.DocumentId is Guid dId && await _uow.Documents.GetByIdAsync(dId, ct) != null)
            docId = dId;

        // 🔧 (2026-09-29, đợt 20 — lượt soi độc lập) Những khoá vừa TẠO trong chính lượt gọi này.
        //
        // Vì sao cần: thẻ vừa tạo ở vòng trước đã nằm trong bảng tra, nên thẻ trượt sau có cùng gợi
        // nhắc hoặc cùng đáp án sẽ rơi vào nhánh "đã có thẻ" và bị đánh dấu QUÊN. Vô nghĩa: nó vừa
        // được tạo với NextReviewAt = hôm nay, đánh dấu quên thêm một lần chỉ làm lịch lùi lại.
        //
        // 🔧 (lượt soi thứ tư, vòng hai) Chú thích trước ở đây nói lý do là "_rate trả NotFound vì Id
        // chưa có trong cơ sở dữ liệu" — SAI. RateFlashcardCommandHandler gọi GetByIdAsync, mà
        // BaseRepository dùng DbSet.FindAsync, và Find TRA CHANGE TRACKER TRƯỚC — nó tìm thấy thực
        // thể đang ở trạng thái Added. Cổng này vẫn cần, nhưng vì lý do trên, không vì NotFound.
        var vuaTao = new HashSet<string>(StringComparer.Ordinal);

        foreach (var t in canOn)
        {
            var khoa = WordShooterRules.Normalize(t.Prompt);
            var khoaDapAn = WordShooterRules.Normalize(t.Answer);

            // 🔧 Xét CẢ HAI khoá, không chỉ khoá gợi nhắc.
            //
            // Bản vá đầu của lượt soi thứ tư chỉ xét `khoa` (gợi nhắc), và như vậy là hụt đúng ca mà
            // `vuaTao` sinh ra để chặn: hai thẻ trượt CÙNG đáp án nhưng khác gợi nhắc. Thẻ thứ nhất
            // tạo flashcard mới; thẻ thứ hai có gợi nhắc khác nên lọt qua cổng, rồi tra theo đáp án
            // lại tìm thấy đúng thẻ vừa tạo ⇒ gọi _rate với một Id chưa có trong cơ sở dữ liệu ⇒
            // NotFound ⇒ không được đếm, và người dùng thấy con số nhỏ hơn số thẻ họ đã tick.
            if (vuaTao.Contains(khoa) || vuaTao.Contains(khoaDapAn)) continue;

            // Tra theo ĐÁP ÁN trước (thẻ sinh từ tài liệu có Front = thuật ngữ), rồi theo GỢI NHẮC
            // (thẻ do chính game tạo có Front = gợi nhắc). Thứ tự này quan trọng: đáp án là thứ
            // định danh khái niệm, gợi nhắc chỉ là một cách diễn đạt về nó.
            if (!theoNoiDung.TryGetValue(khoaDapAn, out var card))
                theoNoiDung.TryGetValue(khoa, out card);

            if (card != null)
            {
                // Đã có thẻ ⇒ đây là một lần ôn THẤT BẠI. Rating = 1 (Again).
                //
                // ⚠️ KHÔNG bỏ qua như CreateFlashcardsFromMistakes làm. Ở đó bỏ qua là đúng vì
                // mục đích là tạo thẻ. Ở đây mục đích khác: người học VỪA CHỨNG MINH là chưa nhớ,
                // nên thẻ phải quay lại diện ôn. Bỏ qua thì thẻ vẫn hẹn 60 ngày nữa và thông tin
                // "vừa quên" bị mất trắng — game đã đo đúng mà hệ thống không ghi nhận.
                // Bọc try/catch quanh TỪNG thẻ, không quanh cả vòng lặp.
                //
                // Vì sao cần: RateFlashcardCommandHandler tự gọi SaveChangesAsync bên trong, nên một
                // thẻ hỏng (thẻ bị xoá ở tab khác, va chạm đồng thời) sẽ ném ra và làm sập CẢ lượt —
                // người học mất luôn những thẻ đã xử lý xong trước đó. Bọc từng thẻ thì phần còn lại
                // vẫn đi tiếp, và con số trả về nói đúng bao nhiêu thẻ thật sự vào được lịch ôn.
                //
                // Vì sao không quanh cả vòng: mất phân biệt "một thẻ lỗi" với "tất cả đều lỗi", mà
                // đó chính là thông tin cần để chọn câu thông báo cho người dùng.
                try
                {
                    var kq = await _rate.HandleAsync(new RateFlashcardCommand
                    {
                        UserId = command.UserId,
                        Dto = new RateFlashcardDto { FlashcardId = card.Id, Rating = 1 }
                    }, ct);

                    if (kq.IsSuccess) soDanhDauQuen++;
                }
                catch
                {
                    // Dọn theo dõi: SaveChangesAsync ném xong thì các thực thể vẫn ở trạng thái
                    // Added/Modified, và lần lưu kế tiếp trong cùng request sẽ thử lại đúng những
                    // dòng vừa gây lỗi rồi ném lần nữa (xem IUnitOfWork.ClearTracking).
                    //
                    // KHÔNG đụng tới soTao: mỗi thẻ mới đã được lưu NGAY ở nhánh tạo bên dưới, nên
                    // soTao chỉ đếm những dòng đã thật sự vào cơ sở dữ liệu. Bản trước đặt soTao = 0
                    // ở đây và báo "không thêm được thẻ nào" cho cả những thẻ đã ghi xong.
                    _uow.ClearTracking();
                }
                continue;
            }

            // Chưa có thẻ ⇒ tạo mới, đến hạn NGAY. Hẹn sang tuần thì lúc đó người học đã quên cả
            // việc mình từng trượt thẻ này — cùng lý do đã ghi ở CreateFlashcardsFromMistakes.
            var moi = new Flashcard
            {
                UserId = command.UserId,
                DocumentId = docId,
                Front = t.Prompt,
                Back = t.Answer,
                NextReviewAt = DateTime.UtcNow,
                Interval = 1,
                EaseFactor = 2.5,
                Repetitions = 0
            };
            await _uow.Flashcards.AddAsync(moi, ct);

            // 🔧 (lượt soi thứ tư, vòng hai) LƯU NGAY từng thẻ, không dồn tới cuối.
            //
            // Vì sao: RateFlashcardCommandHandler TỰ gọi SaveChangesAsync bên trong, nên nó flush
            // luôn mọi thẻ đang chờ lưu của các vòng trước. Dồn tới cuối rồi bắt lỗi ở đó thì không
            // còn cách nào biết thẻ nào đã kịp vào cơ sở dữ liệu và thẻ nào chưa — và bản trước đặt
            // soTao = 0 trong catch, tức báo "không thêm được thẻ nào" cho cả những thẻ ĐÃ ghi thật.
            //
            // Lưu từng thẻ thì soTao luôn bằng đúng số dòng đã ghi, bất kể _rate có tình cờ flush hộ
            // hay không. Nhiều nhất MaxMotLan = 20 lượt lưu một lần bấm — không phải đường nóng.
            try
            {
                await _uow.SaveChangesAsync(ct);
            }
            catch
            {
                _uow.ClearTracking();
                continue;   // thẻ này không vào được; những thẻ trước đã ghi xong nên soTao vẫn đúng
            }

            // Ghi cả hai mặt vào bảng tra, đúng như bảng dựng từ DB — để thẻ trượt thứ hai trong
            // cùng lượt gọi khớp được theo bất kỳ chiều nào. Chỉ đưa vào cổng chống trùng những
            // khoá THẬT SỰ vào được bảng (xem Ghi).
            var khoaTruoc = Ghi(theoNoiDung, moi.Front, moi);
            var khoaSau = Ghi(theoNoiDung, moi.Back, moi);
            if (khoaTruoc != null) vuaTao.Add(khoaTruoc);
            if (khoaSau != null) vuaTao.Add(khoaSau);
            soTao++;
        }

        // Không còn khối lưu dồn ở đây: mỗi thẻ mới đã được lưu ngay trong vòng lặp — xem chú thích
        // ở nhánh tạo thẻ về việc _rate tự gọi SaveChangesAsync.

        await _uow.ActivityLogs.LogAsync(command.UserId, "WordShooterReview:" + run.Id,
            JsonSerializer.Serialize(new { soChon = canOn.Count, soTao, soDanhDauQuen }), ct);
        await _uow.SaveChangesAsync(ct);

        var tong = soTao + soDanhDauQuen;

        // 🔧 (lượt soi thứ tư) Người dùng chọn thẻ mà KHÔNG xử lý được thẻ nào — ví dụ mọi lượt
        // _rate đều trả NotFound vì thẻ đã bị xoá ở tab khác. Không có nhánh này thì câu trả về là
        // "Đã đánh dấu 0 thẻ cần ôn lại — bạn sẽ gặp lại chúng trong buổi ôn hôm nay", một câu nói
        // sai sự thật với người dùng.
        if (tong == 0)
            // 🔧 (lượt soi thứ tư, vòng hai) Câu trước quy oan cho việc thẻ bị xoá và bảo tải lại
            // trang. Nhánh này còn bị chạm khi mọi thẻ được chọn đều gộp về một thẻ vừa tạo (cùng
            // đáp án), và lúc đó tải lại trang không giúp gì. Nói trung tính hơn.
            return Result<int>.Success(0,
                "Những thẻ bạn chọn đã có trong lịch ôn rồi, hoặc không xử lý được. Mở trang Ôn thẻ để xem.");

        var message = soTao > 0 && soDanhDauQuen > 0
            ? $"Đã thêm {soTao} thẻ mới và đánh dấu {soDanhDauQuen} thẻ cũ cần ôn lại — tất cả đến hạn hôm nay."
            : soTao > 0
                ? $"Đã thêm {soTao} thẻ vào bộ flashcard, đến hạn ôn hôm nay."
                : $"Đã đánh dấu {soDanhDauQuen} thẻ cần ôn lại — bạn sẽ gặp lại chúng trong buổi ôn hôm nay.";

        return Result<int>.Success(tong, message);
    }
}
