using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Analysis.Remediation;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Chat.Commands;
using Zenith.Application.Features.Chat.Queries;
using Zenith.Application.Features.Dashboard.Queries;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Application.Features.Export.Queries;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Features.Flashcards.Queries;
using Zenith.Application.Features.Leaderboard.Queries;
using Zenith.Application.Features.Practice.Commands;
using Zenith.Application.Features.Profile.Commands;
using Zenith.Application.Features.Profile.Queries;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Application.Features.Reports.Queries;
using Zenith.Application.Features.Search.Queries;
using Zenith.Application.Features.Tutor.Commands;
using Zenith.Application.Features.Tutor.Queries;
using Zenith.Application.Features.WordShooter.Commands;
using Zenith.Application.Features.WordShooter.Queries;
using Zenith.Infrastructure.Services.Notification;

namespace Zenith.Web.Startup;

/// <summary>
/// 🆕 (2026-11-16, đợt 41) Đăng ký mọi handler của tầng Application — tách khỏi Program.cs.
///
/// VÌ SAO TÁCH: danh sách này mọc dần qua 40 đợt nên trong Program.cs nó nằm rải rác ("Quiz Queries (additional)",
/// "Flashcard Queries (additional)"…), xen giữa cấu hình Hangfire, health check, kho phòng đấu. Người đọc Program.cs
/// để hiểu ứng dụng KHỞI ĐỘNG thế nào phải lướt qua 90 dòng AddScoped. Ở đây chúng được xếp lại THEO TÍNH NĂNG, đúng
/// thứ tự thư mục Zenith.Application/Features, nên muốn biết "tính năng X có những handler nào" chỉ cần nhìn một khối.
///
/// VÌ SAO VẪN LIỆT KÊ TAY (không quét assembly tự đăng ký mọi lớp tên *Handler): dự án không dùng MediatR, controller
/// gọi thẳng handler qua hàm dựng — một danh sách tường minh vừa là tài liệu, vừa để `ValidateOnBuild` (bật sẵn ở môi
/// trường Development) báo lỗi ngay lúc khởi động nếu một handler thiếu phụ thuộc.
///
/// Thứ tự giữa các dòng không ảnh hưởng gì: mỗi kiểu chỉ được đăng ký đúng một lần.
/// </summary>
public static class FeatureHandlerRegistration
{
    public static IServiceCollection AddZenithFeatureHandlers(this IServiceCollection services)
    {
        // ── Xác thực ────────────────────────────────────────────────────────────────────────────
        services.AddScoped<RegisterCommandHandler>();
        services.AddScoped<LoginCommandHandler>();
        services.AddScoped<RefreshTokenCommandHandler>();
        services.AddScoped<ForgotPasswordCommandHandler>();

        // ── Tài liệu: tải lên, đọc, ghi chú, xử lý lại, sản phẩm AI từ tài liệu ─────────────────────
        services.AddScoped<UploadDocumentCommandHandler>();
        services.AddScoped<DeleteDocumentCommandHandler>();
        services.AddScoped<GetDocumentsQueryHandler>();
        services.AddScoped<GetDocumentReaderQueryHandler>();          // đợt 4: trình đọc tài liệu trong app
        services.AddScoped<GetDocumentOutlineQueryHandler>();         // đợt 6: lộ trình học theo mục lục
        services.AddScoped<SaveDocumentNoteCommandHandler>();         // đợt 5: ghi chú + tô sáng trong trình đọc
        services.AddScoped<DeleteDocumentNoteCommandHandler>();
        services.AddScoped<ReprocessDocumentCommandHandler>();        // đợt 25: xử lý lại tài liệu lỗi / kẹt / khi đổi kho vector
        services.AddScoped<GenerateStudyBriefCommandHandler>();       // đợt 23: bản tóm lược để học
        services.AddScoped<GenerateMindMapCommandHandler>();          // đợt 26: sơ đồ tư duy tự sinh
        services.AddScoped<GenerateAudioOverviewCommandHandler>();    // đợt 27: tổng quan âm thanh

        // ── Hỏi tài liệu (RAG) ──────────────────────────────────────────────────────────────────
        services.AddScoped<SendMessageCommandHandler>();
        services.AddScoped<SendMessageStreamCommandHandler>();        // chat streaming SSE (/chat/stream)
        services.AddScoped<GetChatHistoryQueryHandler>();
        services.AddScoped<GetChatSessionsQueryHandler>();
        services.AddScoped<GetOrCreateChatSessionQueryHandler>();
        // 🆕 (2026-11-23, đợt 43) Logic trang chat dời khỏi ChatController.
        services.AddScoped<GetChatPageQueryHandler>();
        services.AddScoped<Zenith.Application.Features.Quizzes.TakeQuizService>();
        services.AddScoped<Zenith.Application.Features.Documents.DocumentPagesService>();
        services.AddScoped<Zenith.Application.Features.Exams.ExamBankScope>();
        services.AddScoped<Zenith.Application.Features.Exams.ExamAdminService>();
        services.AddScoped<Zenith.Application.Features.Admin.Queries.GetAdminUsersQueryHandler>();
        services.AddScoped<GetChunkEvidenceQueryHandler>();
        services.AddScoped<ToggleSocraticCommandHandler>();
        services.AddScoped<GetDocumentChunkQueryHandler>();           // đợt 2: chip nguồn bấm xem được
        services.AddScoped<GetFollowUpQuestionsQueryHandler>();       // đợt 4: 3 câu hỏi gợi ý sau mỗi câu trả lời
        // Kiểm câu trả lời có bám tài liệu không. Scoped chứ không Singleton: nó phụ thuộc IRerankService (Scoped) —
        // Singleton giữ một thể hiện Scoped là captive dependency.
        services.AddScoped<GroundednessChecker>();

        // ── Quiz: sinh, làm, nộp, làm lại câu sai ───────────────────────────────────────────────
        services.AddScoped<GenerateQuizCommandHandler>();
        services.AddScoped<SubmitQuizCommandHandler>();
        services.AddScoped<GetQuizzesQueryHandler>();
        services.AddScoped<GetQuizDetailQueryHandler>();
        services.AddScoped<GetQuizAttemptQueryHandler>();             // dựng lại kết quả cho trang Result
        services.AddScoped<DeleteQuizCommandHandler>();
        services.AddScoped<GenerateDailyChallengeCommandHandler>();   // F-LH-13 thử thách hằng ngày
        services.AddScoped<GenerateMockExamCommandHandler>();         // đợt 5: đề thi thử tổng hợp có đếm ngược
        services.AddScoped<ExplainMistakeCommandHandler>();           // đợt 12: AI giảng lại câu sai
        services.AddScoped<CreateRetryQuizCommandHandler>();          // đợt 4: làm lại chỉ câu sai
        services.AddScoped<CreateFlashcardsFromMistakesCommandHandler>(); // đợt 4: câu sai → thẻ ghi nhớ

        // ── Thẻ ghi nhớ (FSRS) ──────────────────────────────────────────────────────────────────
        services.AddScoped<GenerateFlashcardsCommandHandler>();
        services.AddScoped<RateFlashcardCommandHandler>();
        services.AddScoped<GetFlashcardsQueryHandler>();
        services.AddScoped<GetDueFlashcardQueryHandler>();
        services.AddScoped<GetFsrsStatusQueryHandler>();               // đợt 53: ô "Nhịp quên của bạn"
        services.AddScoped<CreateFlashcardsFromSelectionCommandHandler>(); // đợt 4: bôi đen → thẻ

        // ── Phân tích điểm yếu + vòng chữa ──────────────────────────────────────────────────────
        services.AddScoped<GetWeaknessReportQueryHandler>();
        services.AddScoped<GetWeaknessTrendQueryHandler>();           // biểu đồ xu hướng điểm yếu
        services.AddScoped<GetStudyPlanQueryHandler>();               // đợt 3: kế hoạch ôn từ báo cáo điểm yếu
        services.AddScoped<ExplainMisconceptionsQueryHandler>();      // đợt 15: chẩn đoán hiểu nhầm
        services.AddScoped<FindRootCausesQueryHandler>();             // đợt 16: truy gốc rễ theo bản đồ tiên quyết
        services.AddScoped<GenerateTargetedPracticeCommandHandler>(); // đợt 3: quiz/thẻ nhắm đúng chủ đề yếu
        services.AddScoped<RemediationService>();                     // đợt 29: vòng chữa 6 yếu tố

        // ── Tổng quan, hồ sơ, báo cáo, xếp hạng, tìm kiếm ───────────────────────────────────────
        services.AddScoped<GetDashboardQueryHandler>();
        services.AddScoped<GetProfileQueryHandler>();
        services.AddScoped<UpdateProfileCommandHandler>();
        services.AddScoped<GetWeeklyReportQueryHandler>();            // đợt 26: báo cáo tiến bộ tuần
        services.AddScoped<GetLeaderboardQueryHandler>();
        services.AddScoped<GlobalSearchQueryHandler>();               // backend cho hộp tìm ⌘K

        // ── Gia sư AI ───────────────────────────────────────────────────────────────────────────
        services.AddScoped<GetTutorHomeQueryHandler>();               // đợt 26: màn mở đầu
        services.AddScoped<TutorTeachCommandHandler>();               // đợt 26: bài giảng

        // ── Xuất tệp ────────────────────────────────────────────────────────────────────────────
        services.AddScoped<ExportFlashcardsQueryHandler>();           // đợt 5: bộ thẻ cho Anki
        services.AddScoped<ExportQuizQueryHandler>();                 // đợt 5: đề ôn để in
        services.AddScoped<ExportStudyGuideQueryHandler>();           // đợt 7: đề cương ôn tập
        services.AddScoped<ExportRevisionPackQueryHandler>();         // đợt 12: gói ôn thi

        // ── Trò chơi: thi đấu 1-1 và Bắn Chữ ────────────────────────────────────────────────────
        services.AddScoped<GenerateWordPackCommandHandler>();
        services.AddScoped<SaveWordShooterRunCommandHandler>();
        services.AddScoped<ReviewMissedCardsCommandHandler>();
        services.AddScoped<GetWordPacksQueryHandler>();
        services.AddScoped<GetWordPackForPlayQueryHandler>();
        // Hai kho phòng đấu là SINGLETON có chủ ý: trạng thái một trận phải sống XUYÊN các request. Đăng ký Scoped thì mỗi
        // lời gọi hub thấy một kho rỗng khác nhau (xem DuelRoomStore).
        services.AddSingleton<DuelRoomStore>();
        services.AddSingleton<WordShooterRoomStore>();

        return services;
    }
}
