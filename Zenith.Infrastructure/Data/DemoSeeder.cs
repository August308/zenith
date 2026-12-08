using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zenith.Application.Common;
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

    /// <summary>
    /// 🆕 (2026-12-07, đợt 49) MỐC GIỜ của một buổi học mẫu: buổi tối theo GIỜ VIỆT NAM, đổi ra UTC để lưu.
    ///
    /// Bản cũ viết <c>nowUtc.AddDays(-n).Date.AddHours(19)</c> — "19 giờ" ấy là 19 giờ UTC, tức 2 giờ sáng ở Việt Nam.
    /// Khi đợt 47 sửa "giờ học hiệu quả nhất" sang giờ Việt Nam cho đúng, tài khoản thử nghiệm mà giảng viên dùng để
    /// chấm hiện ngay "Giờ học hiệu quả nhất: 2h – 3h", gợi ý lịch học lúc 02:00 và bài làm lúc 03:18. Tệ hơn: buổi của
    /// HÔM NAY rơi vào 19–22 giờ UTC, tức sau thời điểm gieo, nên báo cáo tuần có bài làm ở TƯƠNG LAI ("08/12 03:18"
    /// khi đang là sáng 07/12).
    ///
    /// Buổi hôm nay chưa tới giờ tối thì CO cả buổi vào khoảng từ 0 giờ tới trước lúc gieo 1 phút, theo cùng tỉ lệ: giữ
    /// đúng thứ tự trước–sau giữa các mốc (quiz tạo trước, bài nộp sau), vẫn nằm trong HÔM NAY để chuỗi ngày và bản đồ
    /// nhiệt tính đúng, và không mốc nào vượt quá hiện tại. Không dời sang hôm qua: kịch bản DemoPlan nói hôm nay có học.
    /// </summary>
    internal static DateTime MocUtc(DateTime nowUtc, int dayOffset, int gioVn, int phut = 0)
    {
        var bayGioVn = VietnamTime.FromUtc(nowUtc);
        var ngayVn = bayGioVn.Date.AddDays(-dayOffset);
        var mocVn = ngayVn.AddHours(gioVn).AddMinutes(phut);
        if (dayOffset == 0)
        {
            // Áp cho MỌI mốc của hôm nay (không chỉ mốc đã quá giờ) — co một nửa, để nguyên một nửa là đảo thứ tự.
            var conLai = Math.Max(0, (bayGioVn - ngayVn).TotalMinutes - 1);
            var tiLe = (mocVn - ngayVn).TotalMinutes / (24 * 60);
            mocVn = ngayVn.AddMinutes(conLai * tiLe);
        }
        return VietnamTime.ToUtc(mocVn);
    }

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
                // 🔧 (2026-12-02, đợt 47) Đoạn bài giảng THẬT (dùng chung với khoá học mẫu) thay cho đoạn "đây là đoạn tài
                // liệu trình diễn…": hỏi đáp trên tài liệu mẫu giờ trích ra được câu trả lời có nghĩa, không phải câu độn.
                Content = DemoAccountSeeder.BaiGiang[i % DemoAccountSeeder.BaiGiang.Length],
                TokenCount = Math.Max(1, DemoAccountSeeder.BaiGiang[i % DemoAccountSeeder.BaiGiang.Length].Length / 4),
                QdrantPointId = null             // xem chú thích lớp: không sinh vector
            });
            soDoan++;
        }

        // ── ② + ③ Quiz, câu hỏi và lượt làm bài ─────────────────────────────────────────────────────────────────
        // 🔧 (2026-12-02, đợt 47) VIẾT LẠI cho khớp mô hình bằng chứng của đợt 46 (LearningEvidence + MasteryEstimate).
        // Bản cũ: MỘT quiz 10 câu (2 câu/chủ đề) làm đi làm lại 20 lần. Từ đợt 46 chỉ LẦN ĐẦU gặp mỗi câu mới là bằng
        // chứng hiểu biết, có trọng số giảm nửa sau 14 ngày, và một chủ đề cần trọng số hiệu dụng ≥ 3 mới "đủ tin cậy"
        // ⇒ cả 30 ngày dữ liệu chỉ còn 2 câu/chủ đề, tất cả từ hơn ba tuần trước ⇒ trang Điểm yếu của tài khoản thử
        // nghiệm hiện "Chưa đủ dữ liệu" — đúng chức năng trọng tâm của buổi chấm.
        // Nay, mỗi chủ đề có NGÂN HÀNG 10 câu trắc nghiệm nội dung thật (2 câu viết tay + 8 câu dựng từ các mệnh đề đã
        // kiểm, xem CauTuMenhDe). Mỗi lượt của kịch bản là một BUỔI luyện tập riêng (một quiz) gồm vài câu MỚI lấy lần
        // lượt từ ngân hàng + vài câu ÔN LẠI (bản sao trỏ về câu gốc bằng SourceQuestionId). Nhờ vậy lần gặp đầu của
        // mỗi câu rải đều 30 ngày — đủ gần để chủ đề nào cũng đủ tin cậy — còn các lần ôn lại cho mô hình trí nhớ dữ liệu.
        //  • Số câu đúng mỗi buổi bám theo điểm của kịch bản (mức thành thạo 42% → 88% cộng tiến bộ dần).
        //  • Câu ôn lại: ưu tiên đúng nếu lần trước đã đúng (trí nhớ); câu sai luôn chọn CÙNG một phương án sai
        //    ⇒ mục "Bạn đang hiểu nhầm điều gì?" có dữ liệu.
        //  • Thời gian từng câu 7–22 giây — luôn đủ để đọc đề. KHÔNG dựng buổi "làm nhanh dưới thời gian đọc": câu nhanh
        //    luôn chỉ được nửa trọng số (LearningEvidence.EvidenceWeight), nên bản thử có buổi đó đọc chủ đề mạnh nhất 88%
        //    ra ~54% và liệt nó vào điểm yếu — dữ liệu mẫu nói ngược chính nó. "Đoán bừa hay giỏi làm nhanh" có test riêng.
        //  • Độ chắc chắn tự báo ở buổi đầu mỗi chủ đề: câu đúng "chắc", câu sai "không chắc" — trừ câu sai mà "chắc" ở
        //    chủ đề yếu nhất (dấu hiệu hiểu nhầm, không chỉ là chưa học).
        var nganHang = new Dictionary<string, List<CauMau>>();
        foreach (var (cd, iCd) in DemoPlan.Topics.Select((t, i) => (t, i)))
            nganHang[cd.Name] = CauTuMenhDe(cd.Name, iCd);

        var rnd = new Random(DemoPlan.Seed + 7);
        var buoi = DemoPlan.Topics.ToDictionary(t => t.Name, _ => 0);
        var daDung = DemoPlan.Topics.ToDictionary(t => t.Name, _ => 0);               // số câu ngân hàng đã đưa ra
        var cauGoc = new Dictionary<(string ChuDe, int Vi), Question>();             // câu gốc đã gieo theo vị trí ngân hàng
        var dungLanTruoc = new Dictionary<Guid, bool>();
        var mucTieuMoi = DemoPlan.Topics.ToDictionary(t => t.Name, _ => 0.0);       // số câu mới "nên đúng" cộng dồn
        var dungMoi = DemoPlan.Topics.ToDictionary(t => t.Name, _ => 0);            // số câu mới đã cho đúng
        var chuDeYeu = DemoPlan.Topics.OrderBy(t => t.Mastery).First().Name;
        const int CauMoiBuoi = 5;
        var soQuiz = 0;

        foreach (var a in luot)
        {
            var nh = nganHang[a.Topic];
            var k = buoi[a.Topic]++;
            // Câu mới của buổi: 3 ở buổi đầu, 2–3 các buổi sau cho tới khi hết ngân hàng.
            var soMoi = Math.Min(k == 0 ? 3 : (k % 2 == 1 ? 3 : 2), nh.Count - daDung[a.Topic]);
            var moi = Enumerable.Range(daDung[a.Topic], soMoi).ToList();
            daDung[a.Topic] += soMoi;
            // Câu ôn lại: các câu gốc đã gặp của chủ đề, ưu tiên câu lần trước sai (đúng cách người ta ôn bài).
            var daGap = cauGoc.Where(x => x.Key.ChuDe == a.Topic).Select(x => x.Value)
                .OrderBy(q => dungLanTruoc.TryGetValue(q.Id, out var d) && d ? 1 : 0).ThenBy(_ => rnd.Next())
                .Take(CauMoiBuoi - soMoi).ToList();

            var quiz = new Quiz
            {
                UserId = userId,
                DocumentId = doc.Id,
                Title = $"{DemoPlan.Marker} Luyện tập {a.Topic} — buổi {k + 1}",
                IsActive = true,
                CreatedAt = MocUtc(nowUtc, a.DayOffset, 19)
            };
            db.Quizzes.Add(quiz); soQuiz++;

            var cauBuoi = new List<(Question Q, Guid Goc)>();
            var thuTu = 0;
            foreach (var vi in moi)
            {
                var m = nh[vi];
                var q = TaoCau(quiz.Id, a.Topic, m, thuTu++, null);
                cauGoc[(a.Topic, vi)] = q;
                cauBuoi.Add((q, q.Id));
            }
            foreach (var goc in daGap)
            {
                var m = nh[cauGoc.First(x => x.Value.Id == goc.Id).Key.Vi];
                cauBuoi.Add((TaoCau(quiz.Id, a.Topic, m, thuTu++, goc.Id), goc.Id));
            }
            quiz.TotalQuestions = cauBuoi.Count;
            db.Questions.AddRange(cauBuoi.Select(x => x.Q));

            // Câu nào đúng — tách hai loại vì mô hình đọc chúng khác nhau:
            //  • Câu MỚI (bằng chứng hiểu biết): số câu đúng cộng dồn theo điểm kịch bản (làm tròn luỹ kế), để tỉ lệ đúng lần
            //    đầu của mỗi chủ đề đúng bằng mức thành thạo đã thiết kế. Bản thử đầu chia "suất đúng" chung cho cả buổi và
            //    ưu tiên câu ôn lại ⇒ câu mới bị mất suất, chủ đề mạnh 78% đọc ra chỉ ~46% và bị gắn "thuộc đáp án".
            //  • Câu ÔN LẠI (bằng chứng trí nhớ): lần trước đúng thì 90% vẫn đúng; lần trước sai thì đúng theo tỉ lệ kịch bản.
            var p = a.Score / 100.0;
            var cauMoi = cauBuoi.Where(x => x.Q.SourceQuestionId == null).Select(x => x.Q.Id).OrderBy(_ => rnd.Next()).ToList();
            mucTieuMoi[a.Topic] += p * cauMoi.Count;
            var soDungMoi = Math.Clamp((int)Math.Round(mucTieuMoi[a.Topic]) - dungMoi[a.Topic], 0, cauMoi.Count);
            dungMoi[a.Topic] += soDungMoi;
            var dungSet = cauMoi.Take(soDungMoi).ToHashSet();
            foreach (var (q, goc) in cauBuoi.Where(x => x.Q.SourceQuestionId != null))
            {
                var tungDung = dungLanTruoc.TryGetValue(goc, out var d) && d;
                if (rnd.NextDouble() < (tungDung ? 0.9 : p)) dungSet.Add(q.Id);
            }
            var soDung = dungSet.Count;

            var traLoi = new Dictionary<string, string>();
            var thoiGian = new Dictionary<string, int>();
            var chacChan = new Dictionary<string, int>();
            foreach (var (q, goc) in cauBuoi)
            {
                var dung = dungSet.Contains(q.Id);
                traLoi[q.Id.ToString()] = dung ? q.CorrectAnswer : PhuongAnSai(q);
                thoiGian[q.Id.ToString()] = 7000 + rnd.Next(15000);
                if (k == 0) chacChan[q.Id.ToString()] = dung || a.Topic == chuDeYeu ? 1 : 0;
                dungLanTruoc[goc] = dung;
            }

            db.QuizAttempts.Add(new QuizAttempt
            {
                UserId = userId,
                QuizId = quiz.Id,
                Score = cauBuoi.Count == 0 ? 0 : soDung * 100 / cauBuoi.Count,
                CorrectCount = soDung,
                TotalCount = cauBuoi.Count,
                TimeTakenSeconds = thoiGian.Values.Sum() / 1000,
                AnswersJson = JsonSerializer.Serialize(traLoi),
                QuestionTimingsJson = JsonSerializer.Serialize(thoiGian),
                ConfidenceJson = chacChan.Count > 0 ? JsonSerializer.Serialize(chacChan) : null,
                // Rải trong buổi tối (giờ Việt Nam) như nhật ký hoạt động (mục ⑤). Xem MocUtc.
                CompletedAt = MocUtc(nowUtc, a.DayOffset, 20, rnd.Next(90)),
                CreatedAt = MocUtc(nowUtc, a.DayOffset, 20)
            });
        }

        // ── ④ Thẻ ghi nhớ: nội dung thật; một phần đến hạn hôm nay để nút "Ôn thẻ" có việc để làm ─
        var soThe = 0;
        foreach (var (cd, i) in DemoPlan.Topics.Select((t, i) => (t, i)))
        {
            for (var k = 0; k < The[i].Length; k++)
            {
                var denHan = (i + k) % 3 == 0;
                db.Flashcards.Add(new Flashcard
                {
                    UserId = userId,
                    DocumentId = doc.Id,
                    Front = The[i][k].Truoc,
                    Back = The[i][k].Sau,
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
                    // Rải trong buổi tối (19h–22h GIỜ VIỆT NAM) để khung "giờ học hiệu quả nhất" có dữ liệu thật
                    // mà tính, thay vì mọi hoạt động rơi đúng một mốc giờ. Xem MocUtc.
                    Timestamp = MocUtc(nowUtc, d.DayOffset, 19 + (k % 4)),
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
        return new Summary(1, soQuiz, luot.Count, soThe, soLog, daCongXp);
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

        // 🆕 (2026-12-02, đợt 47) Những thứ NGƯỜI DÙNG tạo ra quanh dữ liệu mẫu, bị khoá ngoại NoAction trỏ vào tài liệu
        // mẫu nên chặn cả lệnh xoá (SaveChanges hỏng ⇒ không dọn được, không gieo lại được). Trường hợp thật: người chấm
        // bấm "Đọc + hỏi" trên tài liệu mẫu (tạo phiên hỏi đáp gắn tài liệu đó) hoặc "Tạo quiz" từ nó.
        //  • Phiên hỏi đáp gắn tài liệu mẫu: xoá (tin nhắn xoá dây chuyền theo phiên) — không còn tài liệu thì phiên vô nghĩa.
        //  • Quiz KHÔNG mang nhãn nhưng sinh từ tài liệu mẫu: GIỮ lại, chỉ bỏ liên kết tới tài liệu (DocumentId = null),
        //    vì lượt làm bài trên đó là dữ liệu học thật của người dùng (nguyên tắc ③ của lớp này).
        var phienHoi = await db.ChatSessions.Where(s => s.UserId == userId && s.DocumentId != null && docIds.Contains(s.DocumentId.Value)).ToListAsync(ct);
        db.ChatSessions.RemoveRange(phienHoi); xoa += phienHoi.Count;
        var quizNgoai = await db.Quizzes.Where(q => q.DocumentId != null && docIds.Contains(q.DocumentId.Value) && !quizIds.Contains(q.Id)).ToListAsync(ct);
        foreach (var q in quizNgoai) q.DocumentId = null;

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
    /// <summary>Một câu trắc nghiệm mẫu của ngân hàng (nội dung, các phương án, vị trí đáp án, giải thích).</summary>
    private sealed record CauMau(string NoiDung, string[] PhuongAn, int Dung, string GiaiThich, int DoKho);

    /// <summary>
    /// Ngân hàng 10 câu trắc nghiệm của một chủ đề: 2 câu viết tay của khoá học mẫu + 8 câu "phát biểu nào ĐÚNG?" dựng
    /// từ 8 mệnh đề đúng và 4 mệnh đề sai đã kiểm (<see cref="MenhDe"/>).
    /// Vì sao trắc nghiệm 4 phương án thay vì câu Đúng/Sai: ước lượng mức nắm TRỪ phần đoán trúng; với câu Đúng/Sai (may
    /// rủi 50%) người làm đúng 4/10 bị tính ~0%, cả bảng chủ đề lệch hẳn xuống so với mức thành thạo đã thiết kế.
    /// </summary>
    private static List<CauMau> CauTuMenhDe(string chuDe, int iCd)
    {
        var dung = MenhDe[iCd].Where(x => x.Dung).ToList();
        var sai = MenhDe[iCd].Where(x => !x.Dung).ToList();
        var tay = DemoAccountSeeder.CauHoi.Where(c => c.ChuDe == chuDe)
            .Select(c => new CauMau(c.NoiDung, c.PhuongAn, c.Dung, c.GiaiThich, c.DoKho)).ToList();
        var ds = new List<CauMau>();
        // CHỈ dạng "phát biểu nào ĐÚNG?" (1 mệnh đề đúng + 3 mệnh đề sai). Bản thử có thêm dạng "phát biểu nào SAI?" —
        // khi đó phương án người học chọn nhầm là một mệnh đề ĐÚNG, và mục "Bạn đang hiểu nhầm điều gì?" trích nguyên
        // văn nó làm "điều bạn đang hiểu nhầm": màn hình nói một kiến thức đúng là hiểu nhầm. Ở dạng ĐÚNG?, phương án
        // chọn nhầm luôn là mệnh đề sai ⇒ trích ra đúng là niềm tin sai của người học.
        for (var j = 0; j < dung.Count && sai.Count >= 4; j++)
        {
            var bo = j % sai.Count;
            var pa = sai.Where((_, x) => x != bo).Select(x => x.NoiDung).Take(3).ToList();
            var vi = j % 4;                     // đáp án rải đều bốn vị trí, không đoán được theo vị trí
            pa.Insert(vi, dung[j].NoiDung);
            ds.Add(new CauMau($"{chuDe}: phát biểu nào sau đây ĐÚNG?", pa.ToArray(), vi, dung[j].GiaiThich, 2));
        }
        // Câu viết tay xen vào vị trí 0 và 5 để buổi đầu đã có một câu "thật" quen mặt với khoá học mẫu.
        if (tay.Count > 0) ds.Insert(0, tay[0]);
        if (tay.Count > 1) ds.Insert(Math.Min(5, ds.Count), tay[1]);
        return ds;
    }

    private static Question TaoCau(Guid quizId, string chuDe, CauMau m, int thuTu, Guid? goc) => new()
    {
        QuizId = quizId,
        Type = QuestionType.MultipleChoice,
        Content = m.NoiDung,
        OptionsJson = JsonSerializer.Serialize(m.PhuongAn),
        CorrectAnswer = m.PhuongAn[m.Dung],
        Explanation = m.GiaiThich,
        Topic = chuDe,                       // 🔑 khoá của WeaknessEngine
        DifficultyLevel = m.DoKho,
        OrderIndex = thuTu,
        SourceQuestionId = goc               // câu ôn lại trỏ về câu gốc ⇒ LearningEvidence tính là lần gặp lại
    };

    /// <summary>Phương án sai CỐ ĐỊNH của một câu (trắc nghiệm: phương án đứng sau đáp án; đúng/sai: ý ngược lại).</summary>
    private static string PhuongAnSai(Question q)
    {
        var pa = JsonSerializer.Deserialize<string[]>(q.OptionsJson) ?? Array.Empty<string>();
        if (pa.Length < 2) return "";
        var i = Array.IndexOf(pa, q.CorrectAnswer);
        return pa[(i + 1 + pa.Length) % pa.Length];
    }

    // ── Nội dung mẫu (🆕 2026-12-02, đợt 47) ───────────────────────────────────────────────────────────────────────
    // Viết tay, kiểm từng mệnh đề theo SQL Server. Thứ tự chủ đề TRÙNG DemoPlan.Topics. Đáp án Đúng/Sai xen kẽ để không
    // đoán được theo vị trí.

    internal static readonly (string NoiDung, bool Dung, string GiaiThich)[][] MenhDe =
    {
        new[]
        {
            ("Bảng đạt 2NF thì chắc chắn cũng đạt 1NF.", true, "Mỗi dạng chuẩn cao hơn bao gồm mọi yêu cầu của dạng chuẩn thấp hơn."),
            ("Chuẩn hoá luôn làm các truy vấn đọc chạy nhanh hơn.", false, "Chuẩn hoá giảm dư thừa nhưng thường cần thêm phép nối, nên truy vấn đọc có thể chậm hơn."),
            ("Phụ thuộc bắc cầu qua một thuộc tính không khoá là lý do một bảng vi phạm 3NF.", true, "3NF đòi hỏi thuộc tính không khoá chỉ phụ thuộc trực tiếp vào khoá."),
            ("Dạng chuẩn BCNF yếu hơn (dễ đạt hơn) 3NF.", false, "BCNF chặt hơn 3NF: mọi định thuộc của phụ thuộc hàm đều phải là siêu khoá."),
            ("Một ô chứa 'SoDienThoai: 0901, 0902' vi phạm 1NF.", true, "Ô chứa nhiều giá trị là thuộc tính đa trị, trái với yêu cầu giá trị nguyên tố của 1NF."),
            ("Phi chuẩn hoá là lỗi thiết kế và không bao giờ nên dùng.", false, "Phi chuẩn hoá có chủ đích là kỹ thuật hợp lệ để tăng tốc đọc, đổi lại phải kiểm soát dư thừa."),
            ("Bảng đã đạt 1NF có khoá chính chỉ gồm một cột thì cũng đạt 2NF.", true, "Không thể phụ thuộc vào 'một phần' của khoá chỉ có một cột, nên không có phụ thuộc bộ phận."),
            ("Lưu cả ngày sinh và tuổi trong cùng một bảng không gây dư thừa dữ liệu.", false, "Tuổi suy ra được từ ngày sinh; lưu cả hai là dư thừa và dễ lệch nhau theo thời gian."),
            ("Mục tiêu chính của chuẩn hoá là giảm dư thừa và tránh dị thường khi thêm, sửa, xoá.", true, "Dư thừa sinh ra dị thường: sửa một chỗ mà quên chỗ khác, xoá một dòng mất luôn thông tin khác."),
            ("Dị thường cập nhật xảy ra khi cùng một thông tin được lưu ở nhiều dòng.", true, "Sửa thông tin ở một dòng mà không sửa các dòng còn lại làm dữ liệu mâu thuẫn."),
            ("Phụ thuộc hàm X → Y nghĩa là mỗi giá trị của X xác định duy nhất một giá trị của Y.", true, "Đây là định nghĩa phụ thuộc hàm, nền tảng để xét các dạng chuẩn."),
            ("Khi tách bảng để chuẩn hoá, cần bảo đảm nối lại được đúng dữ liệu ban đầu (tách không mất mát).", true, "Tách mất mát tạo ra dòng 'ma' khi nối lại, làm sai dữ liệu."),
        },
        new[]
        {
            ("Một bảng có thể có nhiều khoá ngoại.", true, "Mỗi khoá ngoại tham chiếu tới một bảng (hoặc cùng bảng) khác nhau tuỳ quan hệ."),
            ("Khoá chính gồm nhiều cột (khoá tổ hợp) không được phép trong SQL Server.", false, "SQL Server cho phép khoá chính gồm nhiều cột, ví dụ (MaSV, MaMon) trong bảng điểm."),
            ("Cột khoá ngoại có thể nhận NULL nếu cột đó cho phép NULL.", true, "NULL nghĩa là 'chưa tham chiếu', không vi phạm toàn vẹn tham chiếu."),
            ("Ràng buộc UNIQUE trong SQL Server cho phép nhiều dòng cùng mang NULL.", false, "Trong SQL Server, ràng buộc UNIQUE chỉ chấp nhận đúng một giá trị NULL."),
            ("ON DELETE CASCADE tự xoá các dòng con khi dòng cha bị xoá.", true, "Đây là hành vi lan truyền khi xoá được khai báo trên khoá ngoại."),
            ("Khoá ngoại chỉ được tham chiếu tới khoá chính, không được tham chiếu tới cột có ràng buộc UNIQUE.", false, "Khoá ngoại có thể tham chiếu tới khoá chính hoặc cột có ràng buộc UNIQUE."),
            ("Khoá ngoại có thể tham chiếu tới chính bảng chứa nó.", true, "Ví dụ cột MaQuanLy trong bảng NhanVien tham chiếu tới MaNV của cùng bảng."),
            ("Cột IDENTITY dùng làm khoá thay thế luôn mang ý nghĩa nghiệp vụ.", false, "Khoá thay thế là khoá nhân tạo, cố ý không mang ý nghĩa nghiệp vụ."),
            ("Khoá ứng viên là tập thuộc tính tối thiểu xác định duy nhất mỗi dòng.", true, "Bỏ bớt bất kỳ thuộc tính nào thì không còn xác định duy nhất được nữa."),
            ("Một bảng có thể có nhiều khoá ứng viên nhưng chỉ có một khoá chính.", true, "Khoá chính là một khoá ứng viên được chọn; các khoá còn lại thường đặt ràng buộc UNIQUE."),
            ("Khoá ngoại ngăn việc ghi một mã lớp không tồn tại vào bảng sinh viên.", true, "Đó chính là toàn vẹn tham chiếu mà khoá ngoại bảo đảm."),
            ("ON DELETE SET NULL đặt khoá ngoại của dòng con về NULL khi dòng cha bị xoá.", true, "Cột khoá ngoại phải cho phép NULL thì mới khai báo được hành vi này."),
        },
        new[]
        {
            ("Truy vấn con đứng sau toán tử = trong WHERE phải trả về nhiều nhất một giá trị.", true, "So sánh = cần một giá trị đơn; trả về nhiều dòng sẽ gây lỗi khi chạy."),
            ("Truy vấn con không thể đặt trong mệnh đề FROM.", false, "Truy vấn con trong FROM là bảng dẫn xuất (derived table), dùng như một bảng tạm."),
            ("EXISTS cho kết quả TRUE khi truy vấn con trả về ít nhất một dòng.", true, "EXISTS chỉ kiểm có dòng hay không, không quan tâm giá trị."),
            ("NOT IN và NOT EXISTS luôn cho cùng kết quả, kể cả khi có giá trị NULL.", false, "Nếu truy vấn con có NULL, NOT IN không bao giờ đúng nên trả về rỗng; NOT EXISTS thì không bị ảnh hưởng."),
            ("Toán tử IN tương đương với = ANY.", true, "Cả hai đều đúng khi giá trị bằng ít nhất một phần tử trong tập."),
            ("Về mặt logic, truy vấn con tương quan được tính đúng một lần cho cả truy vấn ngoài.", false, "Truy vấn con tương quan phụ thuộc dòng hiện tại nên về mặt logic được tính lại cho từng dòng."),
            ("Truy vấn con trả về một giá trị có thể dùng trong mệnh đề SELECT để tính một cột.", true, "Đó là truy vấn con vô hướng (scalar subquery)."),
            ("Trong SQL Server, truy vấn con sau IN được dùng ORDER BY tuỳ ý mà không cần TOP.", false, "SQL Server báo lỗi ORDER BY trong truy vấn con trừ khi có TOP, OFFSET hoặc FOR XML."),
            ("Bảng dẫn xuất (truy vấn con trong FROM) phải được đặt bí danh trong SQL Server.", true, "Thiếu bí danh, SQL Server báo lỗi cú pháp."),
            ("Toán tử ALL cho kết quả TRUE khi phép so sánh đúng với mọi giá trị truy vấn con trả về.", true, "Ví dụ Diem > ALL (...) nghĩa là lớn hơn giá trị lớn nhất trong tập."),
            ("Truy vấn con có thể lồng nhiều cấp bên trong nhau.", true, "Mỗi cấp có thể chứa một truy vấn con khác; quá sâu thì khó đọc và khó tối ưu."),
            ("Nhiều truy vấn con tương quan có thể viết lại bằng JOIN hoặc EXISTS để dễ tối ưu hơn.", true, "Viết lại giúp bộ tối ưu chọn kế hoạch nối thay vì tính lại theo từng dòng."),
        },
        new[]
        {
            ("Khi tạo khoá chính trên bảng chưa có clustered index, SQL Server mặc định tạo clustered index cho nó.", true, "Đây là hành vi mặc định, có thể đổi bằng từ khoá NONCLUSTERED."),
            ("Thêm càng nhiều chỉ mục thì mọi thao tác trên bảng càng nhanh.", false, "Chỉ mục tăng tốc đọc nhưng làm chậm INSERT, UPDATE, DELETE và tốn thêm dung lượng."),
            ("Chỉ mục trên cột có rất ít giá trị khác nhau (như Giới tính) thường kém hiệu quả.", true, "Độ chọn lọc thấp nên bộ tối ưu thường quét bảng thay vì dùng chỉ mục."),
            ("Điều kiện WHERE YEAR(NgaySinh) = 2005 tận dụng tốt chỉ mục trên cột NgaySinh.", false, "Bọc cột trong hàm làm điều kiện không dùng được index seek; nên viết thành khoảng ngày."),
            ("Covering index chứa đủ các cột truy vấn cần nên không phải tra lại bảng.", true, "Không cần key lookup, truy vấn đọc ít trang hơn."),
            ("Điều kiện LIKE '%abc' tìm được bằng index seek trên chỉ mục B-tree.", false, "Ký tự đại diện ở đầu chuỗi buộc phải quét, không seek được."),
            ("Một bảng có thể có nhiều chỉ mục nonclustered.", true, "Giới hạn là một clustered index; nonclustered thì có thể có nhiều."),
            ("Thống kê (statistics) không ảnh hưởng gì tới kế hoạch thực thi.", false, "Bộ tối ưu dựa vào thống kê phân bố dữ liệu để ước lượng số dòng và chọn kế hoạch."),
            ("Clustered index quyết định thứ tự lưu vật lý của các dòng trong bảng.", true, "Vì vậy mỗi bảng chỉ có tối đa một clustered index."),
            ("Chỉ mục giúp tìm dòng nhanh mà không phải quét toàn bảng.", true, "Chỉ mục B-tree cho phép tìm theo khoá với số bước tăng chậm theo kích thước bảng."),
            ("Thêm cột INCLUDE vào chỉ mục nonclustered giúp tạo covering index.", true, "Cột INCLUDE nằm ở mức lá của chỉ mục nên truy vấn không phải tra lại bảng."),
            ("Mỗi chỉ mục làm tăng dung lượng lưu trữ của cơ sở dữ liệu.", true, "Chỉ mục là một cấu trúc dữ liệu riêng, chiếm thêm trang lưu trữ."),
        },
        new[]
        {
            ("ROLLBACK huỷ mọi thay đổi chưa COMMIT của giao dịch hiện tại.", true, "ROLLBACK đưa dữ liệu về trạng thái trước khi giao dịch bắt đầu."),
            ("Mức cô lập mặc định của SQL Server là SERIALIZABLE.", false, "Mặc định là READ COMMITTED."),
            ("Mức cô lập READ UNCOMMITTED cho phép dirty read.", true, "Ở mức này giao dịch đọc được dữ liệu người khác sửa mà chưa COMMIT."),
            ("Deadlock xảy ra đơn giản vì một giao dịch chạy quá lâu.", false, "Deadlock là hai (hoặc nhiều) giao dịch chờ khoá của nhau theo vòng tròn."),
            ("Mức SERIALIZABLE ngăn được phantom read.", true, "SERIALIZABLE khoá cả khoảng giá trị nên không xuất hiện dòng 'ma'."),
            ("Khoá chia sẻ (shared lock) chỉ cho một giao dịch đọc một dòng tại một thời điểm.", false, "Nhiều giao dịch có thể cùng giữ khoá chia sẻ để đọc; khoá độc quyền mới loại trừ nhau."),
            ("Durability nghĩa là dữ liệu đã COMMIT vẫn còn sau khi máy chủ khởi động lại.", true, "Nhật ký giao dịch bảo đảm thay đổi đã COMMIT không bị mất."),
            ("Một câu lệnh đơn lẻ không nằm trong BEGIN TRAN thì không chạy như một giao dịch.", false, "Ở chế độ autocommit, mỗi câu lệnh tự là một giao dịch và tự COMMIT."),
            ("Atomicity bảo đảm giao dịch hoặc làm trọn vẹn hoặc không làm gì.", true, "Một phần giao dịch lỗi thì toàn bộ được huỷ."),
            ("Giao dịch giữ khoá độc quyền (exclusive lock) trên dòng mà nó sửa.", true, "Khoá độc quyền ngăn giao dịch khác sửa cùng dòng cho tới khi COMMIT hoặc ROLLBACK."),
            ("Mức cô lập càng cao thì khả năng tranh chấp khoá càng lớn.", true, "Cô lập cao giữ khoá lâu và rộng hơn, đổi lại tránh được nhiều hiện tượng đọc sai."),
            ("SQL Server tự phát hiện deadlock và huỷ một giao dịch làm nạn nhân.", true, "Giao dịch bị chọn nhận lỗi 1205 và phải chạy lại."),
        },
    };

    internal static readonly (string Truoc, string Sau)[][] The =
    {
        new[]
        {
            ("Dạng chuẩn 1 (1NF) yêu cầu gì?", "Mọi thuộc tính chỉ chứa giá trị nguyên tố, không có nhóm lặp."),
            ("2NF loại bỏ loại phụ thuộc nào?", "Phụ thuộc bộ phận: thuộc tính không khoá phụ thuộc vào một phần của khoá chính."),
            ("3NF loại bỏ loại phụ thuộc nào?", "Phụ thuộc bắc cầu qua một thuộc tính không khoá."),
            ("Khi nào nên phi chuẩn hoá?", "Khi cần tăng tốc đọc và chấp nhận dư thừa có kiểm soát."),
        },
        new[]
        {
            ("Khoá chính khác khoá ứng viên thế nào?", "Khoá chính là khoá ứng viên được chọn làm định danh chính của bảng."),
            ("Toàn vẹn tham chiếu là gì?", "Mọi giá trị khoá ngoại phải trỏ tới một dòng tồn tại ở bảng cha, hoặc là NULL."),
            ("ON DELETE CASCADE làm gì?", "Xoá dòng cha thì tự xoá các dòng con tham chiếu tới nó."),
            ("Khoá thay thế (surrogate key) là gì?", "Khoá nhân tạo như cột IDENTITY, không mang ý nghĩa nghiệp vụ."),
        },
        new[]
        {
            ("Truy vấn con tương quan là gì?", "Truy vấn con tham chiếu cột của truy vấn ngoài, được tính lại cho từng dòng."),
            ("Vì sao nên dùng NOT EXISTS thay NOT IN?", "NOT IN trả về rỗng khi truy vấn con có NULL; NOT EXISTS không bị ảnh hưởng."),
            ("Bảng dẫn xuất (derived table) là gì?", "Truy vấn con đặt trong FROM, dùng như một bảng tạm."),
            ("Truy vấn con vô hướng là gì?", "Truy vấn con trả về đúng một giá trị, dùng được trong SELECT hoặc WHERE."),
        },
        new[]
        {
            ("Clustered index quyết định điều gì?", "Thứ tự lưu vật lý của các dòng; mỗi bảng chỉ có một."),
            ("Covering index là gì?", "Chỉ mục chứa đủ mọi cột truy vấn cần nên không phải tra lại bảng."),
            ("Điều kiện non-sargable là gì?", "Điều kiện bọc cột trong hàm (như YEAR(cot)) khiến không dùng được index seek."),
            ("Vì sao chỉ mục làm chậm thao tác ghi?", "Mỗi INSERT, UPDATE, DELETE phải cập nhật thêm cấu trúc chỉ mục."),
        },
        new[]
        {
            ("ACID gồm những tính chất nào?", "Atomicity, Consistency, Isolation, Durability."),
            ("Dirty read là gì?", "Đọc dữ liệu mà giao dịch khác đã sửa nhưng chưa COMMIT."),
            ("Mức cô lập mặc định của SQL Server?", "READ COMMITTED."),
            ("Deadlock là gì?", "Hai giao dịch chờ khoá của nhau; SQL Server chọn một giao dịch làm nạn nhân và huỷ nó."),
        },
    };
}
