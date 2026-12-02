using Zenith.Application.Features.Courses;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Features.Analysis;   // 🔧 (2026-09-11) AttemptScoring: mẫu số + XP
using Zenith.Application.Features.Analysis.Queries;   // 🆕 (đợt 45) RecordSnapshotIfDueAsync
using Zenith.Domain.Common;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;   // 🔧 (đợt 16) QuestionType trong LamSachDapAn
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class SubmitQuizCommand { public Guid UserId { get; set; } public SubmitQuizDto Dto { get; set; } = null!; }

public class SubmitQuizCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly ILogger<SubmitQuizCommandHandler> _logger;

    public SubmitQuizCommandHandler(IUnitOfWork uow, ILogger<SubmitQuizCommandHandler> logger)
    {
        _uow = uow;
        _logger = logger;
    }

    /// <summary>Hai lần nộp giống hệt nhau trong khoảng này được coi là MỘT (bấm đúp, bấm lại khi mạng chậm).</summary>
    public static readonly TimeSpan CuaSoNopTrung = TimeSpan.FromSeconds(15);

    public async Task<Result<QuizResultDto>> HandleAsync(SubmitQuizCommand command, CancellationToken ct = default)
    {
        var dto  = command.Dto;
        var quiz = await _uow.Quizzes.GetWithQuestionsAsync(dto.QuizId, ct);
        if (quiz == null) return Result<QuizResultDto>.NotFound("Không tìm thấy bài quiz");

        // 🔧 (2026-09-03) LỖ HỔNG IDOR — bắt buộc phải kiểm quyền sở hữu ở ĐÂY.
        //
        // Trước bản sửa này handler chỉ kiểm `quiz == null`. Người dùng A chỉ cần POST
        // /quiz/submit với QuizId của người B là tạo được một QuizAttempt mang UserId = A
        // nhưng trỏ tới quiz của B. Sau đó /quiz/result/{attemptId} kiểm quyền theo
        // attempt.UserId nên hợp lệ với A, và trưng ra NGUYÊN VĂN câu hỏi, đáp án đúng và
        // giải thích của bài người khác — đồng thời cộng XP khống và làm bẩn AttemptCount /
        // LastScore của quiz B.
        //
        // Mọi handler quiz khác (GetQuizDetailQuery, DeleteQuizCommand, GetQuizAttemptQuery)
        // đều đã kiểm; riêng đường NỘP BÀI bị bỏ sót — tức là đúng đường ghi dữ liệu, nguy
        // hiểm nhất. Trả NotFound chứ không phải Unauthorized để không xác nhận cho kẻ dò
        // rằng QuizId đó có tồn tại.
        if (!await CourseRules.CanSubmitQuizAsync(_uow, quiz, command.UserId, ct))
            return Result<QuizResultDto>.NotFound("Không tìm thấy bài quiz");

        // 🔧 (2026-11-25, đợt 45) Đọc mốc bắt đầu đang mở NGAY TỪ ĐÂY (trước đây đọc sau khi chấm): bài thích ứng cần
        // nó để chấm. Thứ tự các mốc và cách chọn mốc mới nhất giữ nguyên — xem chú thích ở chỗ dùng ExamClock bên dưới.
        var cacMocMo = (await _uow.QuizStarts.FindAsync(
                s => s.UserId == command.UserId && s.QuizId == dto.QuizId && s.ConsumedAt == null, ct))
            .OrderByDescending(s => s.StartedAt)
            .ToList();
        var mocMo = cacMocMo.FirstOrDefault();

        // 🆕 (2026-11-25, đợt 45) Bài THÍCH ỨNG chấm theo tiến trình MÁY CHỦ giữ, không theo danh sách trình duyệt gửi.
        //
        // Trước đợt 45 các câu đã trả lời đi vòng qua trình duyệt, nên lúc nộp người làm bài sửa được mọi đáp án cũ —
        // sau khi đã dò ra đáp án đúng bằng cách xem năng lực ước lượng đổi theo từng lựa chọn. Nay chỉ lấy: các câu đã
        // chốt ở QuizStart + đáp án của câu cuối đang phục vụ (AdaptiveProgress.ForSubmit). Gán đè dto.Answers có chủ ý:
        // mọi bước phía dưới (chấm, nhận xét thi thử, chẩn đoán nhịp, lưu AnswersJson) đều đọc dto.Answers, và tất cả
        // phải nhìn CÙNG một bộ đáp án đã kiểm.
        // Không có mốc mở (chưa từng mở trang làm bài mà POST thẳng tới đây, hoặc đã nộp rồi) ⇒ từ chối: không có tiến
        // trình nào để chấm, và nhận dto.Answers lúc đó là mở lại đúng lỗ hổng vừa vá.
        if (quiz.IsAdaptive)
        {
            if (mocMo != null)
            {
                dto.Answers = AdaptiveProgress.ForSubmit(
                    AdaptiveProgress.Read(mocMo.AdaptiveAnswersJson), mocMo.ServedQuestionId, dto.Answers);
            }
            else
            {
                // Ngoại lệ duy nhất: NỘP TRÙNG (bấm đúp, mạng chậm). POST đầu đã đóng mốc nên POST thứ hai không còn mốc —
                // mà trình duyệt lại hiện phản hồi của POST thứ hai. Lượt vừa lưu còn trong CuaSoNopTrung thì nạp lại ĐÚNG
                // đáp án của lượt đó: phép kiểm nộp trùng bên dưới (LuotTrung) sẽ nhận ra và trả nguyên kết quả đã lưu,
                // không tạo lượt mới. Ngoài cửa sổ đó thì không có gì hợp lệ để chấm.
                // Tên khác "ganNhat": biến mẫu "is { } ganNhat" ở phép kiểm nộp trùng bên dưới có phạm vi cả thân hàm (CS0136).
                var luotVuaLuu = (await _uow.Quizzes.GetAttemptsAsync(command.UserId, dto.QuizId, ct)).FirstOrDefault();
                if (luotVuaLuu == null || (DateTime.UtcNow - luotVuaLuu.CompletedAt).Duration() >= CuaSoNopTrung)
                    return Result<QuizResultDto>.Failure("Lượt làm bài thích ứng này đã kết thúc hoặc chưa bắt đầu — hãy mở lại bài.");
                dto.Answers = DocDapAnDaLuu(luotVuaLuu.AnswersJson);
            }
        }

        // 🆕 (2026-09-01) Bài THÍCH ỨNG chỉ chấm những câu ĐÃ ĐƯỢC PHỤC VỤ.
        //
        // Lý do bắt buộc: kho câu hỏi của bài thích ứng cố ý lớn hơn số câu phải làm (làm 10
        // câu trên kho 15 — xem AdaptiveQuizEngine). Nếu vẫn chấm trên toàn kho như bài thường
        // thì 5 câu chưa bao giờ được hỏi sẽ bị tính là SAI, và người làm đúng cả 10/10 vẫn
        // chỉ được 67 điểm — lỗi hiện ra ngay từ lượt làm đầu tiên.
        // Bài thường giữ NGUYÊN hành vi cũ: câu bỏ trống tính là sai.
        var graded = quiz.IsAdaptive
            ? quiz.Questions.Where(q => dto.Answers.ContainsKey(q.Id)).ToList()
            : quiz.Questions.ToList();

        int correct = 0;
        var qResults = new List<QuestionResultDto>();
        foreach (var q in graded)
        {
            dto.Answers.TryGetValue(q.Id, out var selected);

            // 🔧 (2026-09-02, đợt 4) Chấm qua AnswerMatcher thay vì so sánh chuỗi thô. Câu
            // ĐIỀN KHUYẾT cần chấm khoan dung (hoa/thường, dấu tiếng Việt, khoảng trắng), và
            // luật đó phải GIỐNG HỆT ở cả năm nơi có chấm điểm — xem AnswerMatcher.
            var isCorrect = AnswerMatcher.IsCorrect(q.Type, selected, q.CorrectAnswer);
            if (isCorrect) correct++;
            qResults.Add(new QuestionResultDto { QuestionId = q.Id, Content = q.Content, SelectedAnswer = selected ?? "", CorrectAnswer = AnswerMatcher.DisplayAnswer(q.Type, q.CorrectAnswer), Explanation = q.Explanation, Topic = q.Topic, IsCorrect = isCorrect, DifficultyLevel = q.DifficultyLevel, Type = q.Type });
        }

        // 🔧 (2026-09-11) Mẫu số bài thích ứng là số câu PHẢI làm, không phải số câu trình duyệt
        // gửi lên — xem AttemptScoring.ScoreDenominator (nộp 1 câu đúng từng được 100 điểm).
        int total = AttemptScoring.ScoreDenominator(
            quiz.IsAdaptive, graded.Count, quiz.AdaptiveLength, quiz.Questions.Count);
        int score = total > 0 ? (int)Math.Round((double)correct / total * 100) : 0;

        // 🔧 (2026-09-04) KIỂM CHỨNG cờ hết giờ thay vì tin tuyệt đối vào trình duyệt.
        //
        // dto.RanOutOfTime là dữ liệu do CLIENT tự khai. Ai cũng POST được RanOutOfTime = true
        // để nhận lời khuyên nhẹ nhàng "vấn đề của bạn là TỐC ĐỘ" thay vì "còn hổng nhiều" —
        // tự lừa mình, nhưng lời khuyên sai thì tính năng mất hết giá trị.
        //
        // Máy chủ CÓ dữ liệu để đối chiếu: TimeTakenSeconds và TimeLimitSeconds. Chỉ chấp nhận
        // cờ khi thời gian làm bài thực sự chạm giới hạn (trừ hao 5 giây cho độ trễ mạng).
        //
        // Cố ý KHÔNG từ chối bài nộp hay trừ điểm: TimeTakenSeconds cũng do client gửi, và
        // người mất mạng giữa chừng không đáng bị phạt.
        //
        // 🔧 (2026-09-18, đợt 15) Chuyển phép kiểm này LÊN TRƯỚC khi dựng lượt làm bài, vì giờ
        // giá trị đã kiểm chứng được LƯU XUỐNG (QuizAttempt.RanOutOfTime) chứ không chỉ dùng để
        // chọn một câu nhận xét rồi bỏ.
        //
        // 🔧 (2026-10-07, đợt 23) Đoạn chú thích trên mô tả luật CŨ. Nay thời gian làm bài và cờ
        // hết giờ tính từ MỐC BẮT ĐẦU GHI Ở MÁY CHỦ (bảng QuizStart, tạo lúc mở trang làm bài) —
        // xem ExamClock.Resolve. dto.TimeTakenSeconds chỉ còn dùng khi không tìm thấy mốc nào.
        // Bình thường chỉ có MỘT mốc mở. Có hơn một khi hai tab cùng mở câu đầu trong cùng một
        // khoảnh khắc; lấy mốc MỚI NHẤT (có lợi cho người làm vài mili-giây, vô hại). (cacMocMo/mocMo đọc ở đầu hàm — đợt 45.)
        var lucNop = DateTime.UtcNow;
        var dongHo = ExamClock.Resolve(mocMo?.StartedAt, lucNop, quiz.TimeLimitSeconds, dto.TimeTakenSeconds, dto.RanOutOfTime);
        var heGio = dongHo.RanOutOfTime;

        // 🔧 (2026-09-11) Hỏi TRƯỚC khi thêm lượt mới, nếu không lượt vừa thêm sẽ tự đếm chính nó.
        var cacLuotTruoc = await _uow.Quizzes.GetAttemptsAsync(command.UserId, dto.QuizId, ct);
        // Có thể bị TÍNH LẠI trong vòng thử lại bên dưới khi va chạm phiên bản, nên không để
        // readonly: trang Kết quả phải hiện đúng thứ THẬT SỰ đã xảy ra, không phải dự đoán ban đầu.
        var laLuotDau = cacLuotTruoc.Count == 0;
        // 🆕 (2026-11-25, đợt 45) Bài "Làm lại câu sai" không có XP kể cả ở lượt đầu — xem AttemptScoring.EarnsXp.
        var laBaiLamLai = quiz.RetryOfAttemptId != null;
        var dapAnDaLam = JsonSerializer.Serialize(LamSachDapAn(dto.Answers, quiz));

        // 🆕 (2026-11-23, đợt 43) NỘP TRÙNG ⇒ trả lại lượt vừa lưu, không tạo lượt thứ hai.
        //
        // Bấm đúp "Nộp bài" (hay mạng chậm, bấm lại vì tưởng chưa ăn) gửi hai POST giống hệt nhau. Mỗi POST trước đây
        // tạo một QuizAttempt ⇒ lịch sử có hai lượt y nhau, mà phân tích điểm yếu đếm theo MỌI lượt nên mỗi câu sai
        // bị tính hai lần. Nhận diện: cùng người, cùng bài, đáp án giống hệt lượt gần nhất, cách nhau dưới
        // CuaSoNopTrung. Làm lại thật thì phải mở lại bài và chọn lại từng câu — không thể rơi vào cửa sổ này.
        // Nút "Nộp bài" ở Take.cshtml cũng tự khoá sau lần bấm đầu; đây là lớp chặn thứ hai cho mọi đường khác.
        //
        // 🔧 (2026-11-24, đợt 44) Bản đợt 43 trả về một kết quả THIẾU: không có nhận xét thi thử, nhận xét nhịp làm
        // bài, cờ "lượt làm lại", cờ thử thách/nhân đôi XP. Mà khi bấm đúp, trang người học THẤY chính là phản hồi của
        // POST thứ hai (trình duyệt bỏ phản hồi đầu) ⇒ đề thi thử mất hẳn lời nhận xét. Nay dựng lại đủ từ lượt đã lưu.
        if (LuotTrung(cacLuotTruoc, dapAnDaLam, lucNop) is { } ganNhat)
            return Result<QuizResultDto>.Success(await KetQuaLuotDaLuuAsync(ganNhat, cacLuotTruoc));

        // Dựng kết quả trả về — dùng chung cho lượt vừa lưu và cho lượt trùng đã lưu từ trước (đợt 44), để hai đường
        // không bao giờ lệch nhau về những gì trang Kết quả được biết.
        QuizResultDto DungKetQua(Guid maLuot, int thoiGianLam, bool hetGio, string? thoiGianTungCau,
            bool luotDau, bool thuThach, bool nhanDoiXp, string? doChac)
        {
            // 🆕 (2026-09-03, đợt 5) Nhận xét riêng cho đề thi thử.
            //
            // Đếm số câu ĐÃ TRẢ LỜI (có mặt trong dto.Answers và không rỗng) chứ không dùng
            // correct: người bỏ trống 10 câu vì hết giờ khác hẳn người trả lời hết nhưng sai 10
            // câu, dù cả hai cùng ra một điểm số.
            var soCauDaLam = quiz.Questions.Count(q =>
                dto.Answers.TryGetValue(q.Id, out var a) && !string.IsNullOrWhiteSpace(a));
            var nhanXetThiThu = quiz.IsMockExam
                ? MockExamRules.BuildVerdict(score, soCauDaLam, total, hetGio)
                : null;

            // 🆕 (2026-09-18, đợt 15) CHẨN ĐOÁN THEO NHỊP LÀM BÀI.
            //
            // Dùng chính chuỗi thời gian đã làm sạch. Không có số liệu (trình duyệt cũ, JS tắt) thì
            // ResponseDiagnosis tự trả về chuỗi rỗng và trang Kết quả không hiện gì — không có nhánh riêng nào phải
            // bảo trì.
            // 🔧 (2026-11-30, đợt 46) Bài làm lại câu sai / lần nộp lại: câu đều là câu ĐÃ GẶP ⇒ không khen "thành thạo"
            // hay nghi "may" chỉ vì trả lời nhanh (xem ResponseDiagnosis.Verdict).
            var nhanXetNhip = ResponseDiagnosis.Verdict(ResponseDiagnosis.Summarize(
                ResponseDiagnosis.Classify(DungCauDeChanDoan(quiz, dto, thoiGianTungCau, doChac), hetGio)),
                repeatedItems: laBaiLamLai || !luotDau);

            return new QuizResultDto { AttemptId = maLuot, QuizId = dto.QuizId, Score = score, CorrectCount = correct, TotalCount = total, TimeTakenSeconds = thoiGianLam, Questions = qResults, IsDailyChallenge = thuThach, DoubleXpAwarded = nhanDoiXp, IsRepeatAttempt = !luotDau, IsRetryQuiz = laBaiLamLai, IsMockExam = quiz.IsMockExam, MockExamVerdict = nhanXetThiThu, PaceVerdict = nhanXetNhip };
        }

        // Kết quả của một lượt TRÙNG đã lưu: điểm và câu đúng tính lại từ đáp án (giống hệt lượt kia), còn thời gian,
        // cờ hết giờ, nhịp từng câu và XP lấy đúng như lượt đã lưu — trang Kết quả phải kể lại thứ ĐÃ xảy ra.
        async Task<QuizResultDto> KetQuaLuotDaLuuAsync(QuizAttempt luot, IReadOnlyList<QuizAttempt> moiLuot)
        {
            // Lượt kia là lượt đầu ⇔ trước nó không có lượt nào (moiLuot xếp mới → cũ, đã gồm chính nó).
            var luotDau = moiLuot.Count(x => x.CompletedAt <= luot.CompletedAt) == 1;
            var thuThach = await GenerateDailyChallengeCommandHandler.FindActiveChallengeQuizIdAsync(_uow, command.UserId, ct) == dto.QuizId;
            var nhanDoi = luotDau && DailyChallengeRules.QualifiesForDoubleXp(thuThach, VietnamTime.FromUtc(luot.CompletedAt));
            return DungKetQua(luot.Id, luot.TimeTakenSeconds, luot.RanOutOfTime, luot.QuestionTimingsJson, luotDau, thuThach, nhanDoi, luot.ConfidenceJson);
        }

        var attempt = new QuizAttempt
        {
            UserId = command.UserId,
            QuizId = dto.QuizId,
            Score = score,
            CorrectCount = correct,
            TotalCount = total,
            TimeTakenSeconds = dongHo.TimeTakenSeconds,
            AnswersJson = dapAnDaLam,
            CompletedAt = lucNop,

            // 🆕 (2026-09-18, đợt 15) LƯU LẠI hai thứ trước đây bị vứt đi ngay sau khi dùng:
            // cờ hết giờ (để câu chưa kịp làm không bị tính là "không biết") và thời gian từng
            // câu (để tách "sai vì ẩu" khỏi "sai vì chưa nắm"). Xem ResponseDiagnosis.
            RanOutOfTime = heGio,
            QuestionTimingsJson = LamSachThoiGian(dto.QuestionTimingsJson),
            // 🆕 (2026-11-30, đợt 46) Độ chắc chắn tự báo — chỉ giữ câu thuộc bài này VÀ đã trả lời. Xem LamSachDoChac.
            ConfidenceJson = LamSachDoChac(dto.ConfidenceJson, quiz, dto.Answers)
        };
        await _uow.Quizzes.AddAttemptAsync(attempt, ct);

        // 🆕 (2026-10-07, đợt 23) ĐÓNG mốc bắt đầu — trong CÙNG lượt lưu với lượt làm bài.
        //
        // Phải cùng một lượt lưu: nếu lượt làm bài được ghi mà mốc vẫn mở, lần làm lại kế tiếp sẽ
        // dùng tiếp đúng mốc đó và đồng hồ của lượt mới bắt đầu từ giữa chừng lượt cũ.
        // Hàm cục bộ vì vòng thử lại bên dưới gọi ClearTracking — mốc phải được nạp và đóng LẠI
        // sau mỗi lần dọn, cùng lý do lượt làm bài phải được thêm lại.
        //
        // Đóng TẤT CẢ mốc đang mở chứ không chỉ mốc vừa dùng: sót một mốc (ca hai tab ở trên) thì
        // lần làm lại sẽ nhặt đúng nó.
        async Task DongMocAsync()
        {
            foreach (var mo in cacMocMo)
            {
                var moc = await _uow.QuizStarts.GetByIdAsync(mo.Id, ct);
                if (moc != null && moc.ConsumedAt == null) moc.ConsumedAt = lucNop;
            }
        }
        await DongMocAsync();

        // 🆕 (2026-08-29) F-LH-13: nhân đôi XP nếu đây là bài "Thử thách hằng ngày" VÀ nộp
        // trước 12h trưa. Tra cứu qua dấu trong UserActivityLog (xem DailyChallengeRules) nên
        // không cần thêm cột nào vào bảng Quizzes.
        var challengeQuizId = await GenerateDailyChallengeCommandHandler
            .FindActiveChallengeQuizIdAsync(_uow, command.UserId, ct);
        var isDailyChallenge = challengeQuizId.HasValue && challengeQuizId.Value == dto.QuizId;
        // 🔧 (2026-09-03) VietnamTime.Now thay cho DateTime.Now — trên Linux DateTime.Now là giờ
        // UTC (biến môi trường TZ đặt lúc chạy không đổi được TimeZoneInfo.Local đã cache),
        // nên mốc "trước 12 giờ trưa" lệch đúng 7 tiếng. Xem Common/VietnamTime.
        // 🔧 (2026-09-11) Nhân đôi chỉ áp cho lượt đầu — nộp lại thử thách trước 12h từng được
        // nhân đôi mỗi lần. Cờ này còn điều khiển băng "Nhân đôi XP!" ở trang kết quả, nên phải
        // khớp với XP thật sự được cộng.
        var doubleXp = laLuotDau && DailyChallengeRules.QualifiesForDoubleXp(isDailyChallenge, VietnamTime.Now);

        var user = await _uow.Users.GetByIdAsync(command.UserId, ct);
        if (user != null)
        {
            // 🔧 (2026-09-11) Lượt làm lại được 0 XP — xem AttemptScoring.XpForAttempt.
            var earned = AttemptScoring.XpForAttempt(score, AttemptScoring.EarnsXp(laLuotDau, laBaiLamLai), doubleXp);
            user.XpPoints += earned;
            // 🔧 (2026-08-25) FIX BUG: XpPoints tăng dần nhưng Level chưa từng được tính lại ở
            // đâu cả — luôn đứng yên ở 1 (giá trị RegisterCommand gán lúc đăng ký). Tính lại mỗi
            // lần XP thay đổi để cột Level trong DB luôn khớp XpPoints thật.
            user.Level = LevelCalculator.CalculateLevel(user.XpPoints);
            await _uow.Users.UpdateAsync(user, ct);
        }

        // 🔧 (2026-09-18) Ghi nhật ký TRƯỚC, rồi lưu MỘT LẦN cho cả lượt làm bài, XP và nhật ký.
        //
        // Bản cũ lưu hai lần: lượt làm + XP trước, nhật ký sau. Hỏng giữa hai lần (mất kết nối,
        // huỷ request) để lại XP đã cộng mà không có dấu vết hoạt động — mà
        // DailyChallengeRules.FindActiveChallengeQuizIdAsync lại đọc chính nhật ký đó, nên
        // trạng thái thử thách lệch hẳn. LogAsync chỉ AddAsync nên gom chung được.
        await _uow.ActivityLogs.LogAsync(command.UserId, "SubmitQuiz:" + dto.QuizId + ":" + score, null, ct);

        // 🆕 (2026-09-18, đợt 15) CHỐNG CỘNG XP HAI LẦN KHI NỘP TRÙNG.
        //
        // Khối XP ở trên là đọc–sửa–ghi: đọc XpPoints, cộng, ghi lại. Bấm đúp nút Nộp trên mạng
        // chậm là hai yêu cầu cùng đọc một giá trị cũ, cùng kết luận "đây là lượt đầu" (nên cùng
        // được nhân đôi XP), rồi cùng ghi đè — một phần XP biến mất còn phần thưởng được trao
        // hai lần. Bảng xếp hạng là tính năng trung tâm của phần động lực học nên chỗ này phải
        // chắc, và nó cũng là thứ farm được một cách tầm thường.
        //
        // User.RowVersion khiến EF đưa phiên bản dòng vào mệnh đề WHERE, nên lần lưu đến sau
        // KHÔNG ghi được và TrySaveChangesAsync trả về false. Khi đó đọc lại và tính lại: lần
        // này truy vấn đếm lượt sẽ THẤY lượt của yêu cầu kia, nên laLuotDau thành false và phần
        // thưởng nhân đôi không được trao lần thứ hai. Đó mới là chỗ sửa triệt để, không chỉ vá
        // chuyện mất XP.
        // 🔧 (2026-09-19, đợt 16) THỬ LẠI CÓ VÒNG, và lần cuối thì CỨU LƯỢT LÀM BÀI.
        //
        // Bản đợt 15 chỉ thử lại đúng MỘT lần, và lần thử lại ấy gọi SaveChangesAsync trần —
        // không bắt va chạm. Ba yêu cầu chồng nhau (bấm Nộp ba lần, hoặc một tab khác vừa cộng
        // XP cho cùng người này) là lần lưu thứ hai ném DbUpdateConcurrencyException ra tận
        // giữa màn hình. Mà đó lại chính là lần lưu mang theo LƯỢT LÀM BÀI: người học làm xong
        // cả bài rồi mất trắng, đúng điều mà chú thích bên dưới hứa sẽ không xảy ra.
        //
        // Nay: thử lại tối đa SoLanThuLai lần, và nếu vẫn va chạm thì bỏ phần cộng XP (tiền
        // thưởng, mất thì tiếc) để giữ bằng được lượt làm bài (công sức, mất là hỏng).
        const int SoLanThuLai = 3;
        var daLuu = await _uow.TrySaveChangesAsync(ct);

        for (var lan = 0; !daLuu && lan < SoLanThuLai; lan++)
        {
            _uow.ClearTracking();

            var luotTruocLai = await _uow.Quizzes.GetAttemptsAsync(command.UserId, dto.QuizId, ct);

            // 🆕 (2026-11-24, đợt 44) Va chạm phiên bản ở đây CHÍNH LÀ ca hai lần nộp chạy song song (bấm đúp trên mạng
            // chậm): yêu cầu kia vừa lưu xong lượt của nó. Phép kiểm trùng ở trên không thấy được lượt đó (lúc ấy nó
            // chưa có trong CSDL), nên phải kiểm LẠI ở đây — không thì vẫn ra hai lượt y nhau.
            if (LuotTrung(luotTruocLai, dapAnDaLam, lucNop) is { } trungLai)
                return Result<QuizResultDto>.Success(await KetQuaLuotDaLuuAsync(trungLai, luotTruocLai));

            var laLuotDauLai = luotTruocLai.Count == 0;
            var doubleXpLai = laLuotDauLai
                && DailyChallengeRules.QualifiesForDoubleXp(isDailyChallenge, VietnamTime.Now);

            // 🔧 (2026-09-19) CẬP NHẬT luôn hai cờ dùng cho trang Kết quả. Giữ giá trị cũ thì
            // người thua cuộc đua vẫn thấy băng rôn "Nhân đôi XP!" trong khi thực tế được cộng
            // 0 XP — màn hình nói một đằng, số dư một nẻo.
            laLuotDau = laLuotDauLai;
            doubleXp = doubleXpLai;

            // Lần thử CUỐI thì không đụng vào dòng người dùng nữa: chính nó là chỗ va chạm, và
            // giữ lượt làm bài quan trọng hơn vài chục XP.
            var lanCuoi = lan == SoLanThuLai - 1;
            if (!lanCuoi)
            {
                var nguoiDungMoi = await _uow.Users.GetByIdAsync(command.UserId, ct);
                if (nguoiDungMoi != null)
                {
                    nguoiDungMoi.XpPoints += AttemptScoring.XpForAttempt(score, AttemptScoring.EarnsXp(laLuotDauLai, laBaiLamLai), doubleXpLai);
                    nguoiDungMoi.Level = LevelCalculator.CalculateLevel(nguoiDungMoi.XpPoints);
                    await _uow.Users.UpdateAsync(nguoiDungMoi, ct);
                }
            }

            // ClearTracking đã gỡ lượt làm bài và dòng nhật ký khỏi bộ theo dõi ⇒ thêm lại.
            // Lượt làm bài thì người học đã làm thật, không được vì va chạm mà mất.
            await _uow.Quizzes.AddAttemptAsync(attempt, ct);
            await DongMocAsync();   // 🆕 (đợt 23) ClearTracking vừa gỡ cả thay đổi này
            await _uow.ActivityLogs.LogAsync(command.UserId, "SubmitQuiz:" + dto.QuizId + ":" + score, null, ct);
            daLuu = await _uow.TrySaveChangesAsync(ct);
        }

        if (!daLuu)
        {
            _logger.LogWarning("Nộp quiz {QuizId} của {UserId}: va chạm phiên bản sau {SoLan} lần thử, lượt làm bài KHÔNG lưu được",
                dto.QuizId, command.UserId, SoLanThuLai);

            // PHẢI báo thất bại. Trả về Success kèm AttemptId của một dòng chưa từng được ghi
            // thì controller chuyển hướng sang /quiz/result/{id}, trang đó tra không thấy và
            // người học nhận "Không tìm thấy kết quả" sau khi vừa làm xong cả bài — hỏng mà
            // trông như lỗi ngẫu nhiên, không ai lần ra được.
            return Result<QuizResultDto>.Failure(
                "Hệ thống đang bận nên chưa lưu được bài nộp. Bạn hãy thử nộp lại — kết quả vừa làm vẫn còn trên màn hình.");
        }

        // 🆕 (2026-11-25, đợt 45) Ảnh điểm yếu (biểu đồ xu hướng) ghi Ở ĐÂY thay cho trong GET /analysis — xem
        // GetWeaknessReportQueryHandler.RecordSnapshotIfDueAsync. Lượt làm bài đã lưu xong ở trên; ảnh chỉ là dữ liệu
        // phụ cho biểu đồ, nên lỗi ở bước này được ghi nhật ký rồi BỎ QUA — không được biến một lần nộp thành công
        // thành trang lỗi (WeaknessSnapshotJob lúc 2 giờ sáng sẽ bù).
        try
        {
            await GetWeaknessReportQueryHandler.RecordSnapshotIfDueAsync(_uow, command.UserId, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _uow.ClearTracking();
            _logger.LogWarning(ex, "Nộp quiz {QuizId}: không ghi được ảnh điểm yếu cho {UserId}", dto.QuizId, command.UserId);
        }

        return Result<QuizResultDto>.Success(DungKetQua(attempt.Id, dongHo.TimeTakenSeconds, heGio,
            attempt.QuestionTimingsJson, laLuotDau, isDailyChallenge, doubleXp, attempt.ConfidenceJson));
    }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Đọc lại đáp án của một lượt ĐÃ LƯU (đã qua LamSachDapAn lúc lưu). Hỏng thì trả rỗng — chỉ
    /// dùng cho ca nộp trùng của bài thích ứng, và rỗng nghĩa là phép kiểm nộp trùng không khớp ⇒ lượt bị chấm 0 thay vì
    /// ném lỗi giữa chừng.
    /// </summary>
    private static Dictionary<Guid, string> DocDapAnDaLuu(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<Guid, string>();
        try { return JsonSerializer.Deserialize<Dictionary<Guid, string>>(json) ?? new Dictionary<Guid, string>(); }
        catch (JsonException) { return new Dictionary<Guid, string>(); }
    }

    /// <summary>
    /// Lượt gần nhất là bản TRÙNG của lần nộp này: đáp án giống hệt và cách nhau dưới <see cref="CuaSoNopTrung"/>.
    /// So theo giá trị tuyệt đối: ở ca hai POST song song, lượt của yêu cầu kia có thể mang mốc nộp muộn hơn mốc
    /// của yêu cầu này vài mili-giây.
    /// </summary>
    public static QuizAttempt? LuotTrung(IReadOnlyList<QuizAttempt> cacLuot, string dapAnDaLam, DateTime lucNop)
        => cacLuot.FirstOrDefault() is { } ganNhat
           && (lucNop - ganNhat.CompletedAt).Duration() < CuaSoNopTrung
           && ganNhat.AnswersJson == dapAnDaLam
            ? ganNhat
            : null;

    /// <summary>
    /// Ghép ba nguồn thành danh sách câu cho bộ chẩn đoán: kết quả chấm, có trả lời hay không,
    /// và thời gian của từng câu.
    ///
    /// Chỉ lấy những câu THỰC SỰ được tính điểm (AttemptScoring.ShouldCount) — kho câu dự trữ
    /// của bài thích ứng mà người học không hề nhìn thấy không được xuất hiện ở đây, nếu không
    /// chúng sẽ bị đếm thành "chưa làm tới" và làm nhiễu hẳn lời nhận xét.
    /// </summary>
    private static List<ResponseDiagnosis.Item> DungCauDeChanDoan(
        Quiz quiz, SubmitQuizDto dto, string? timingsJson, string? confidenceJson = null)
    {
        Dictionary<Guid, double> thoiGian;
        try
        {
            thoiGian = string.IsNullOrWhiteSpace(timingsJson)
                ? new Dictionary<Guid, double>()
                : JsonSerializer.Deserialize<Dictionary<Guid, double>>(timingsJson!) ?? new();
        }
        catch (JsonException) { thoiGian = new Dictionary<Guid, double>(); }

        Dictionary<Guid, int> doChac;
        try
        {
            doChac = string.IsNullOrWhiteSpace(confidenceJson)
                ? new Dictionary<Guid, int>()
                : JsonSerializer.Deserialize<Dictionary<Guid, int>>(confidenceJson!) ?? new();
        }
        catch (JsonException) { doChac = new Dictionary<Guid, int>(); }

        var ds = new List<ResponseDiagnosis.Item>();
        foreach (var q in quiz.Questions)
        {
            var daTraLoi = dto.Answers.TryGetValue(q.Id, out var chon) && !string.IsNullOrWhiteSpace(chon);
            if (!AttemptScoring.ShouldCount(quiz.IsAdaptive, daTraLoi)) continue;

            double? giay = thoiGian.TryGetValue(q.Id, out var ms) && ms > 0 ? ms / 1000.0 : null;
            // 🆕 (2026-11-30, đợt 46) Thêm thời gian ĐỌC tối thiểu của chính câu này, xác suất đoán trúng và độ chắc chắn
            // tự báo — để "đúng mà nhanh" chỉ bị nghi là may khi nhanh hơn cả thời gian đọc đề, không phải khi nhanh hơn
            // các câu khác trong bài (xem ResponseDiagnosis, đầu lớp).
            var phuongAn = Zenith.Application.Features.Analysis.LearningEvidence.DocPhuongAn(q.OptionsJson);
            ds.Add(new ResponseDiagnosis.Item(
                AnswerMatcher.IsCorrect(q.Type, chon, q.CorrectAnswer),
                daTraLoi,
                giay,
                AbilityEstimator.DifficultyOf(q),
                ReadSeconds: Zenith.Application.Features.Analysis.LearningEvidence.ReadSecondsOf(q.Content, phuongAn),
                Chance: Zenith.Application.Features.Analysis.LearningEvidence.ChanceOf(q.Type, phuongAn.Count),
                Confident: doChac.TryGetValue(q.Id, out var c) ? c == 1 : null));
        }
        return ds;
    }

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Làm sạch độ chắc chắn tự báo trước khi lưu — cùng tinh thần LamSachThoiGian: chuỗi do
    /// trình duyệt gửi đi thẳng vào cột nvarchar(max) rồi được trang Phân tích đọc lại. Chỉ giữ câu THUỘC bài này và
    /// ĐÃ được trả lời (độ chắc chắn của câu bỏ trống là vô nghĩa), giá trị chỉ 0/1. Hỏng ⇒ null, không bao giờ ném.
    /// </summary>
    public static string? LamSachDoChac(string? raw, Quiz quiz, IReadOnlyDictionary<Guid, string>? answers)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 20_000) return null;
        try
        {
            var bang = JsonSerializer.Deserialize<Dictionary<Guid, int>>(raw);
            if (bang == null || bang.Count == 0) return null;
            var cuaBai = quiz.Questions.Select(q => q.Id).ToHashSet();
            var sach = bang
                .Where(kv => cuaBai.Contains(kv.Key) && kv.Value is 0 or 1
                             && answers is not null && answers.TryGetValue(kv.Key, out var a) && !string.IsNullOrWhiteSpace(a))
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            return sach.Count == 0 ? null : JsonSerializer.Serialize(sach);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Kiểm và làm sạch chuỗi thời gian từng câu trước khi lưu.
    ///
    /// Không lưu thẳng chuỗi client gửi: nó vào thẳng cột nvarchar(max) và sẽ được các lớp
    /// phân tích đọc lại bằng JsonSerializer. Một chuỗi 5MB rác vừa phình cơ sở dữ liệu vừa
    /// làm mọi lần đọc sau đó ném ngoại lệ — mà lỗi sẽ nổ ở TRANG PHÂN TÍCH, cách xa chỗ gây
    /// ra hàng tuần. Giải mã thử ngay tại đây, hỏng thì lưu null.
    /// </summary>
    private static string? LamSachThoiGian(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw.Length > 20_000) return null;   // 20KB thừa sức cho vài trăm câu

        try
        {
            var bang = JsonSerializer.Deserialize<Dictionary<Guid, double>>(raw);
            if (bang == null || bang.Count == 0) return null;

            // Chỉ giữ giá trị hợp lý: âm là vô nghĩa, quá 2 tiếng cho MỘT câu thì chắc chắn là
            // người học để tab mở rồi đi chỗ khác — con số đó sẽ bóp méo trung bình thời gian.
            var sach = bang
                .Where(kv => kv.Value > 0 && kv.Value <= 2 * 60 * 60 * 1000)
                .ToDictionary(kv => kv.Key, kv => Math.Round(kv.Value));

            return sach.Count == 0 ? null : JsonSerializer.Serialize(sach);
        }
        catch (JsonException) { return null; }
    }


    /// <summary>
    /// 🆕 (2026-09-19, đợt 16) LỌC ĐÁP ÁN TRƯỚC KHI LƯU: câu trắc nghiệm chỉ được nhận đúng một
    /// trong các phương án của chính nó.
    ///
    /// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// AnswersJson là chữ do TRÌNH DUYỆT gửi lên và trước đợt này được lưu nguyên văn. Nó không
    /// chỉ nằm im trong cơ sở dữ liệu: DistractorAnalysis đọc nó ra rồi ĐƯA THẲNG VÀO LỜI NHẮC
    /// gửi cho mô hình ("Học sinh đã chọn (3 lần): …"). Một người sửa form, nộp cùng một bài ba
    /// lần với "đáp án" là một đoạn chỉ thị, là biến endpoint chẩn đoán thành một cổng gọi mô
    /// hình miễn phí chạy bằng khoá API của chủ hệ thống.
    ///
    /// Chặn ở ĐÂY chứ không chặn lúc dựng lời nhắc, vì đây là nơi dữ liệu đi vào hệ thống — mọi
    /// chỗ đọc về sau đều được bảo vệ một lần cho tất cả.
    ///
    /// Điền khuyết thì KHÔNG lọc được theo danh sách (bản chất là chữ tự do), nên chỉ cắt ngắn.
    /// Việc một chuỗi dài bị cắt còn 300 ký tự đã đủ làm hỏng mọi chỉ thị nhét kèm.
    /// </summary>
    private static Dictionary<Guid, string> LamSachDapAn(Dictionary<Guid, string>? answers, Quiz quiz)
    {
        const int MaxTuDo = 300;
        var kq = new Dictionary<Guid, string>();
        if (answers == null) return kq;

        var theoId = quiz.Questions.ToDictionary(q => q.Id);
        foreach (var kv in answers)
        {
            if (!theoId.TryGetValue(kv.Key, out var cau)) continue;   // câu không thuộc bài này
            var chon = (kv.Value ?? string.Empty).Trim();

            // Rỗng thì GIỮ KHOÁ với giá trị rỗng, không bỏ hẳn. Bài thích ứng nhận diện "câu đã
            // được hỏi" bằng việc có mặt trong AnswersJson; bỏ khoá đi là câu đó biến mất khỏi
            // trang Kết quả trong khi vẫn nằm trong mẫu số, thành ra "9 câu" dưới tiêu đề "9/10".
            if (chon.Length == 0) { kq[kv.Key] = string.Empty; continue; }

            if (cau.Type == QuestionType.FillInBlank)
            {
                kq[kv.Key] = chon.Length <= MaxTuDo ? chon : chon[..MaxTuDo];
                continue;
            }

            List<string> phuongAn;
            try { phuongAn = JsonSerializer.Deserialize<List<string>>(cau.OptionsJson ?? "[]") ?? new(); }
            catch (JsonException) { phuongAn = new(); }

            // Không đọc được danh sách phương án ⇒ vẫn phải chặn chữ tự do, nên cắt ngắn như
            // nhánh điền khuyết thay vì tin tưởng hoàn toàn.
            if (phuongAn.Count == 0)
            {
                kq[kv.Key] = chon.Length <= MaxTuDo ? chon : chon[..MaxTuDo];
                continue;
            }

            // So khớp không phân biệt hoa thường CHỈ để kiểm tra tính hợp lệ, nhưng lưu lại
            // ĐÚNG CHUỖI NGƯỜI DÙNG GỬI.
            //
            // Vì sao không lưu nguyên văn phương án trong đề: AnswerMatcher chấm bằng so sánh
            // Ordinal (phân biệt hoa thường). Nếu ở đây ta "sửa" "true" thành "True" thì lúc nộp
            // câu đó bị chấm SAI, còn trang Kết quả và bộ phân tích đọc lại chuỗi đã sửa nên
            // chấm ĐÚNG — cùng một câu ra hai kết quả, và không ai tin được con số nào nữa.
            var hopLe = phuongAn.Any(p => string.Equals(p?.Trim(), chon, StringComparison.OrdinalIgnoreCase));
            if (hopLe) kq[kv.Key] = chon;
            // Không khớp phương án nào ⇒ BỎ QUA: coi như bỏ trống, và chấm điểm phía trên đã
            // tính nó là sai rồi nên người dùng không được lợi gì.
        }
        return kq;
    }
}
