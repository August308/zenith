using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zenith.Application.Features.Demo;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) GIEO DỮ LIỆU TRÌNH DIỄN cho MỘT tài khoản.
///
/// Kịch bản (ngày nào học, điểm bao nhiêu) nằm ở <see cref="DemoPlan"/> bên tầng Ứng dụng và
/// có test riêng; lớp này chỉ dịch kịch bản đó thành các hàng trong cơ sở dữ liệu.
///
/// ━━ BA NGUYÊN TẮC AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① MỌI thứ gieo ra đều mang nhãn <see cref="DemoPlan.Marker"/> trong tiêu đề (và đuôi
///    ":demo" trong nhật ký hoạt động). Không có nhãn thì sau buổi bảo vệ không còn cách nào
///    phân biệt dữ liệu giả với dữ liệu học thật của chính mình — và xoá nhầm là mất hẳn.
/// ② Gieo lần hai KHÔNG chồng lên lần một: tự dọn sạch phần cũ trước. Bấm hai lần mà ra sáu
///    mươi ngày lịch sử lẫn lộn là kiểu hỏng khó nhận ra nhất, vì màn hình vẫn "có dữ liệu".
/// ③ Không đụng tới bất cứ hàng nào KHÔNG mang nhãn. Xoá dữ liệu demo là thao tác an toàn
///    tuyệt đối, kể cả chạy nhầm trên tài khoản đang có dữ liệu thật.
///
/// ━━ VÌ SAO KHÔNG TẠO TÀI LIỆU CÓ VECTOR ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài liệu demo có đoạn văn thật (đọc được, tìm được bằng từ khoá) nhưng KHÔNG có điểm trong
/// Qdrant: sinh embedding là gọi mạng có tính phí và có thể hỏng đúng lúc đang demo. Nhánh tìm
/// theo từ khoá vẫn chạy nên chat trên tài liệu này vẫn ra kết quả — kém hơn một chút, nhưng
/// không bao giờ làm hỏng buổi trình diễn.
/// </summary>
public static class DemoSeeder
{
    /// <summary>
    /// Dòng nhật ký ghi PHẦN XP mà lần gieo đã cộng thêm. Kết thúc bằng ":demo" như mọi dòng demo
    /// khác nên ClearAsync tự dọn — nhưng phải ĐỌC nó ra TRƯỚC khi xoá để trừ lại đúng phần đó.
    /// </summary>
    public const string XpSnapshotAction = "DemoXpSnapshot:demo";

    /// <summary>Kết quả gieo, để controller báo lại bằng con số cụ thể chứ không phải "xong".</summary>
    public sealed record Summary(int Documents, int Quizzes, int Attempts, int Flashcards, int Logs, int Xp);

    /// <summary>
    /// Hành động ghi vào nhật ký cho một ngày học.
    ///
    /// PHẢI bắt đầu bằng một tiền tố NẰM TRONG StudyStreak.StudyActionPrefixes, nếu không bản đồ
    /// nhiệt và chuỗi ngày sẽ trống trơn — mà đó chính là thứ cần trình diễn. Xoay vòng ba loại
    /// hành vi có thật để nhật ký trông như của người dùng thật chứ không phải một cột lặp lại.
    /// Đuôi ":demo" là thứ ClearAsync dùng để nhận ra và dọn.
    /// </summary>
    /// <remarks>
    /// ⚠️ NGOẶC quanh phép chia dư là BẮT BUỘC: "chiSo % 3 switch {...}" bị C# hiểu thành
    /// "chiSo % (3 switch {...})" — biểu thức switch bám vào số 3 chứ không bám vào cả phép
    /// tính — và trình dịch báo "không dùng được toán tử % giữa int và string".
    /// </remarks>
    private static string ActionFor(int chiSo) => (chiSo % 3) switch
    {
        0 => "SubmitQuiz:demo",
        1 => "ReviewFlashcard:demo",
        _ => "RagChat:demo"
    };

    /// <summary>Gieo lại từ đầu. Trả về số lượng từng loại đã tạo.</summary>
    public static async Task<Summary> SeedAsync(AppDbContext db, Guid userId, DateTime nowUtc, CancellationToken ct = default)
    {
        await ClearAsync(db, userId, ct);

        var ngay = DemoPlan.BuildDays();
        var luot = DemoPlan.BuildAttempts(ngay);

        // ── ① Tài liệu + các đoạn ────────────────────────────────────────────────────────
        var doc = new Document
        {
            UserId = userId,
            Title = $"{DemoPlan.Marker} Cơ sở dữ liệu — Chương 3: Thiết kế quan hệ",
            FilePath = "",                       // không có tệp thật trên Cloudinary
            FileType = "pdf",
            FileSizeBytes = 1_240_000,
            Status = DocumentStatus.Ready,
            Summary = "Tài liệu mẫu dùng để trình diễn: chuẩn hoá, khoá, truy vấn lồng nhau, chỉ mục và giao dịch.",
            TotalChunks = DemoPlan.Topics.Count,
            // 🔧 (2026-11-30, đợt 47) Đoạn mẫu viết thẳng theo định dạng hiện hành. Thiếu dòng này thì TextFormatVersion = 0
            // ⇒ màn đọc hiện dải "Tài liệu này được đọc theo cách cũ" ngay trên tài liệu dùng để trình diễn.
            TextFormatVersion = Document.CurrentTextFormat,
            CreatedAt = nowUtc.AddDays(-DemoPlan.Days)
        };
        db.Documents.Add(doc);

        var soDoan = 0;
        foreach (var (cd, i) in DemoPlan.Topics.Select((t, i) => (t, i)))
        {
            db.DocumentChunks.Add(new DocumentChunk
            {
                DocumentId = doc.Id,
                ChunkIndex = i,
                Content = DoanMau(cd.Name),
                TokenCount = 120,
                QdrantPointId = null             // xem chú thích lớp: không sinh vector
            });
            soDoan++;
        }

        // ── ② Quiz + câu hỏi ─────────────────────────────────────────────────────────────
        var quiz = new Quiz
        {
            UserId = userId,
            DocumentId = doc.Id,
            Title = $"{DemoPlan.Marker} Kiểm tra chương 3",
            TotalQuestions = DemoPlan.Topics.Count * 2,
            IsActive = true,
            CreatedAt = nowUtc.AddDays(-DemoPlan.Days)
        };
        db.Quizzes.Add(quiz);

        var cauHoi = new List<Question>();
        var thuTu = 0;
        foreach (var cd in DemoPlan.Topics)
        {
            for (var k = 0; k < 2; k++)
            {
                var dung = $"Phương án đúng về {cd.Name.ToLowerInvariant()}";
                cauHoi.Add(new Question
                {
                    QuizId = quiz.Id,
                    Type = QuestionType.MultipleChoice,
                    Content = $"Câu hỏi mẫu {k + 1} về {cd.Name}?",
                    OptionsJson = JsonSerializer.Serialize(new[]
                    {
                        dung,
                        $"Phương án sai thứ nhất về {cd.Name.ToLowerInvariant()}",
                        $"Phương án sai thứ hai về {cd.Name.ToLowerInvariant()}",
                        $"Phương án sai thứ ba về {cd.Name.ToLowerInvariant()}"
                    }),
                    CorrectAnswer = dung,
                    Explanation = $"Đây là câu hỏi trình diễn thuộc chủ đề {cd.Name}.",
                    Topic = cd.Name,             // 🔑 khoá của WeaknessEngine
                    OrderIndex = thuTu++
                });
            }
        }
        db.Questions.AddRange(cauHoi);

        // ── ③ Lượt làm bài ───────────────────────────────────────────────────────────────
        // AnswersJson phải khớp số câu đúng với Score, nếu không trang Kết quả và WeaknessEngine
        // sẽ nói hai điều khác nhau về cùng một lượt — người xem sẽ phát hiện ngay.
        // Thứ tự "ai được làm đúng trước": chủ đề THÀNH THẠO CAO đứng đầu. Mỗi lượt chỉ làm đúng
        // soDung câu đầu trong thứ tự này, nên gộp qua 20 lượt thì tỉ lệ đúng của mỗi chủ đề xếp
        // đúng theo mức thành thạo đã thiết kế.
        //
        // ⚠️ Bản đầu chọn câu đúng theo VỊ TRÍ, với hai câu của chủ đề bài đó đứng trước. Vì mọi
        // điểm đều ≥ 40 nên chủ đề của bài LUÔN đúng hết, và kết quả là WeaknessEngine đọc ra một
        // bảng ĐẢO NGƯỢC hoàn toàn: chủ đề yếu nhất hiện 100%, chủ đề mạnh nhất hiện 23%. Dữ liệu
        // demo nói ngược lại chính nó là lỗi tệ nhất có thể có ở đây, vì trông vẫn "có dữ liệu".
        var thanhThao = DemoPlan.Topics.ToDictionary(t => t.Name, t => t.Mastery);
        var boCau = cauHoi.OrderByDescending(q => thanhThao.TryGetValue(q.Topic, out var m) ? m : 0)
                          .ThenBy(q => q.OrderIndex)
                          .ToList();

        foreach (var a in luot)
        {
            var bo = boCau.Take(a.TotalCount).ToList();
            var soDung = a.Score * bo.Count / 100;

            var traLoi = new Dictionary<string, string>();
            for (var i = 0; i < bo.Count; i++)
                traLoi[bo[i].Id.ToString()] = i < soDung ? bo[i].CorrectAnswer : "Phương án sai thứ nhất về " + bo[i].Topic.ToLowerInvariant();

            db.QuizAttempts.Add(new QuizAttempt
            {
                UserId = userId,
                QuizId = quiz.Id,
                Score = a.Score,
                CorrectCount = soDung,
                TotalCount = bo.Count,
                TimeTakenSeconds = a.TimeTakenSeconds,
                AnswersJson = JsonSerializer.Serialize(traLoi),
                CompletedAt = nowUtc.AddDays(-a.DayOffset),
                CreatedAt = nowUtc.AddDays(-a.DayOffset)
            });
        }

        // ── ④ Thẻ ghi nhớ: một phần đến hạn hôm nay để nút "Ôn thẻ" có việc để làm ────────
        var soThe = 0;
        foreach (var (cd, i) in DemoPlan.Topics.Select((t, i) => (t, i)))
        {
            for (var k = 0; k < 4; k++)
            {
                var denHan = (i + k) % 3 == 0;
                db.Flashcards.Add(new Flashcard
                {
                    UserId = userId,
                    DocumentId = doc.Id,
                    Front = $"{cd.Name} — khái niệm {k + 1}",
                    Back = $"Nội dung trình diễn cho {cd.Name.ToLowerInvariant()} (khái niệm {k + 1}).",
                    NextReviewAt = denHan ? nowUtc.AddHours(-2) : nowUtc.AddDays(1 + k),
                    Interval = 1 + k,
                    Repetitions = k,
                    Stability = 2.5 + k,
                    Difficulty = 5,
                    State = k == 0 ? FsrsState.New : FsrsState.Review,
                    LastReviewAt = k == 0 ? null : nowUtc.AddDays(-(k + 1)),
                    CreatedAt = nowUtc.AddDays(-DemoPlan.Days)
                });
                soThe++;
            }
        }

        // ── ⑤ Nhật ký hoạt động: nguồn của chuỗi ngày và bản đồ nhiệt ─────────────────────
        var soLog = 0;
        var dem = 0;
        foreach (var d in ngay.Where(x => x.Studied))
        {
            for (var k = 0; k < d.Actions; k++)
            {
                db.UserActivityLogs.Add(new UserActivityLog
                {
                    UserId = userId,
                    Action = ActionFor(dem++),
                    // Rải trong ngày (19h–22h) để khung "giờ học hiệu quả nhất" có dữ liệu thật
                    // mà tính, thay vì mọi hoạt động rơi đúng một mốc giờ.
                    Timestamp = nowUtc.AddDays(-d.DayOffset).Date.AddHours(19 + (k % 4)),
                    MetadataJson = null
                });
                soLog++;
            }
        }

        // ── ⑥ XP ─────────────────────────────────────────────────────────────────────────
        // GHI LẠI phần XP cộng thêm vào một dòng nhật ký mang nhãn demo, để ClearAsync trừ lại
        // đúng phần đó. Không có dòng này thì "xoá dữ liệu trình diễn" vẫn để lại XP và thứ hạng
        // thổi phồng vĩnh viễn — trái hẳn với câu hứa "dữ liệu thật của bạn không bị đụng tới".
        var xp = DemoPlan.XpFor(luot, ngay);
        var daCongXp = 0;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user != null && user.XpPoints < xp)
        {
            db.UserActivityLogs.Add(new UserActivityLog
            {
                UserId = userId,
                Action = XpSnapshotAction,
                Timestamp = nowUtc,
                // Ghi PHẦN CỘNG THÊM, không phải mốc cũ: lúc dọn ta trừ đúng phần này ra. Ghi mốc
                // rồi gán ngược về mốc sẽ ăn mất số XP người dùng kiếm được THẬT trong lúc dữ liệu
                // demo còn nằm đó — mất XP thật là thứ không bao giờ được phép xảy ra.
                MetadataJson = JsonSerializer.Serialize(new { xpDaCong = xp - user.XpPoints })
            });
            daCongXp = xp - user.XpPoints;
            user.XpPoints = xp;
        }

        await db.SaveChangesAsync(ct);
        // Báo lại ĐÚNG phần XP đã cộng (0 nếu tài khoản vốn đã cao hơn), không báo tổng của kịch
        // bản — nói "+422 XP" trong khi không cộng gì là một con số sai ngay trên màn hình.
        return new Summary(1, 1, luot.Count, soThe, soLog, daCongXp);
    }

    /// <summary>
    /// Xoá SẠCH dữ liệu demo của một người, và chỉ dữ liệu demo.
    ///
    /// Nhận dạng bằng nhãn trong tiêu đề (tài liệu, quiz) và bằng tiền tố ":demo" trong nhật ký.
    /// Thẻ ghi nhớ và lượt làm bài đi theo tài liệu/quiz nên xoá theo khoá ngoại của chúng —
    /// KHÔNG lọc theo tên, vì người dùng hoàn toàn có thể có thẻ tự tạo trùng tên.
    /// </summary>
    public static async Task<int> ClearAsync(AppDbContext db, Guid userId, CancellationToken ct = default)
    {
        var docIds = await db.Documents
            .Where(d => d.UserId == userId && d.Title.Contains(DemoPlan.Marker))
            .Select(d => d.Id).ToListAsync(ct);

        var quizIds = await db.Quizzes
            .Where(q => q.UserId == userId && q.Title.Contains(DemoPlan.Marker))
            .Select(q => q.Id).ToListAsync(ct);

        var xoa = 0;

        var attempts = await db.QuizAttempts.Where(a => a.UserId == userId && quizIds.Contains(a.QuizId)).ToListAsync(ct);
        db.QuizAttempts.RemoveRange(attempts); xoa += attempts.Count;

        var questions = await db.Questions.Where(q => quizIds.Contains(q.QuizId)).ToListAsync(ct);
        db.Questions.RemoveRange(questions); xoa += questions.Count;

        var quizzes = await db.Quizzes.Where(q => quizIds.Contains(q.Id)).ToListAsync(ct);
        db.Quizzes.RemoveRange(quizzes); xoa += quizzes.Count;

        var cards = await db.Flashcards.Where(f => f.UserId == userId && f.DocumentId != null && docIds.Contains(f.DocumentId.Value)).ToListAsync(ct);
        db.Flashcards.RemoveRange(cards); xoa += cards.Count;

        var chunks = await db.DocumentChunks.Where(c => docIds.Contains(c.DocumentId)).ToListAsync(ct);
        db.DocumentChunks.RemoveRange(chunks); xoa += chunks.Count;

        var docs = await db.Documents.Where(d => docIds.Contains(d.Id)).ToListAsync(ct);
        db.Documents.RemoveRange(docs); xoa += docs.Count;

        var logs = await db.UserActivityLogs.Where(l => l.UserId == userId && l.Action.EndsWith(":demo")).ToListAsync(ct);

        // Trả lại phần XP mà lần gieo đã cộng. Con số này được GHI LẠI lúc gieo chứ không tính
        // lại, vì kịch bản có thể đã đổi giữa hai lần chạy và khi đó phép tính lại sẽ trừ sai.
        var moc = logs.LastOrDefault(l => l.Action == XpSnapshotAction);
        if (moc?.MetadataJson is string js)
        {
            try
            {
                // 🔧 (2026-10-21, đợt 25) `using` để trả bộ đệm của JsonDocument ngay sau khi đọc xong.
                int daCong;
                using (var mocJson = JsonDocument.Parse(js))
                    daCong = mocJson.RootElement.GetProperty("xpDaCong").GetInt32();
                var u = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
                // Trừ đúng phần đã cộng, và không bao giờ để XP âm. Phần kiếm được thật trong lúc
                // dữ liệu demo còn đó được giữ nguyên.
                if (u != null && daCong > 0) u.XpPoints = Math.Max(0, u.XpPoints - daCong);
            }
            catch (JsonException) { /* mốc hỏng ⇒ giữ nguyên XP, thà thừa còn hơn xoá nhầm XP thật */ }
            catch (KeyNotFoundException) { }
        }

        db.UserActivityLogs.RemoveRange(logs); xoa += logs.Count;

        // Lời nhắc: hiện SeedAsync chưa tạo cái nào, nhưng giữ mệnh đề này để nếu sau có thêm thì
        // đường dọn đã sẵn sàng — quên bổ sung ở đây là cách dữ liệu demo sót lại.
        var reminders = await db.StudyReminders.Where(r => r.UserId == userId && r.Title.Contains(DemoPlan.Marker)).ToListAsync(ct);
        db.StudyReminders.RemoveRange(reminders); xoa += reminders.Count;

        await db.SaveChangesAsync(ct);
        return xoa;
    }

    /// <summary>Đoạn văn mẫu cho một chủ đề — đủ dài để nhánh tìm theo từ khoá có việc làm.</summary>
    private static string DoanMau(string chuDe) =>
        $"{chuDe}. Đây là đoạn tài liệu trình diễn thuộc chủ đề {chuDe.ToLowerInvariant()}. " +
        "Nội dung được tạo sẵn để minh hoạ các tính năng đọc tài liệu, tìm kiếm theo từ khoá, " +
        "tạo thẻ ghi nhớ từ đoạn bôi đen và hỏi đáp có trích dẫn nguồn. " +
        $"Trong phần này, người học cần nắm được định nghĩa, ví dụ minh hoạ và các lỗi thường gặp khi áp dụng {chuDe.ToLowerInvariant()} vào một lược đồ thực tế.";
}
