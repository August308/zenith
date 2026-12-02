# 📚 Danh mục tính năng Zenith

> Bản kiểm kê đầy đủ, cập nhật 08/10/2026 (đợt 24). Mỗi dòng ghi kèm **tệp chính** để tra nhanh khi
> bảo vệ đồ án — hỏi tính năng nào, mở đúng tệp đó.
>
> Quy ước đọc: tầng **Application** chứa luật (hàm thuần, có unit test), tầng **Infrastructure**
> chứa cài đặt cụ thể (cơ sở dữ liệu, dịch vụ ngoài), tầng **Web** chỉ điều phối và hiển thị.

---

## 1. Tài liệu

| Tính năng | Tệp chính |
|---|---|
| Tải lên PDF/DOCX/PPTX (Cloudinary, có đường lui tải xuống có ký) | `Zenith.Infrastructure/Services/Storage/CloudinaryStorageService.cs`, `Features/Documents/Commands/UploadDocumentCommand.cs` |
| Xử lý nền: tách đoạn → embed → Qdrant | `Zenith.Infrastructure/Services/Background/DocumentProcessingJob.cs`, `Services/Documents/ChunkingService.cs` |
| Rút chữ theo DÒNG và CỘT (không dùng `page.Text`) | `Zenith.Infrastructure/Services/Documents/DocumentTextExtractor.cs` |
| Dọn chữ: bỏ đầu/chân trang lặp, tách đoạn | `Zenith.Application/Features/Documents/TextCleanup.cs` |
| Trình đọc chia đoạn, mục lục tự động | `Views/Document/Read.cshtml`, `Features/Documents/DocumentOutline.cs` |
| Ghi chú / bôi đen trong trình đọc | `Domain/Entities/DocumentNote.cs`, `Features/Documents/Commands/SaveDocumentNoteCommand.cs` |
| Tạo thẻ ghi nhớ từ đoạn bôi đen | `Features/Flashcards/Commands/CreateFlashcardsFromSelectionCommand.cs` |
| Xuất đề cương ôn tập | `Features/Export/StudyGuideBuilder.cs` |
| 🆕 **Nhận ra PDF quét** (dừng xử lý, hướng dẫn OCR) | `Features/Documents/ExtractionQuality.cs` |
| 🆕 Đọc PPTX theo thứ tự trình chiếu, kèm ghi chú diễn giả | `Infrastructure/Services/Documents/DocumentTextExtractor.cs` (`DocTuPptx`) |
| 🆕 Tiến độ xử lý 7 bước đẩy thời gian thực | `Background/DocumentProcessingJob.cs` (`BaoTienDoAsync`), `zenith.js` (`capNhatTienDoTaiLieu`) |
| 🆕 **Bản tóm lược để học** (5 ý chính · thuật ngữ · câu hỏi gợi ý) | `Features/Documents/StudyBrief.cs`, `Commands/GenerateStudyBriefCommand.cs`, `Views/Document/Detail.cshtml` |
| 🆕 **Màn chia đôi đọc + hỏi** (bấm nguồn ⇒ cuộn tới đoạn, tô sáng) | `Views/Document/Study.cshtml`, `wwwroot/js/study.js`, `Views/Shared/_ChatPanel.cshtml` |

**Chịu lỗi:** Qdrant hỏng KHÔNG làm hỏng tài liệu — đoạn văn vẫn được lưu, tài liệu vẫn Ready,
chỉ mất nhánh tìm theo vector (`DocumentProcessingJob`, cờ `vectorHong`).

## 2. Hỏi đáp có dẫn nguồn (RAG)

| Tính năng | Tệp chính |
|---|---|
| Trả lời theo dòng (SSE), có đường lui khi hỏng | `Features/Chat/Commands/SendMessageStreamCommand.cs`, `Controllers/ChatController.cs` |
| Tìm kiếm LAI: vector + BM25, trộn RRF, xếp hạng lại | `Features/Chat/RagRetrievalService.cs`, `HybridSearch.cs`, `Bm25Ranker.cs` |
| Viết lại câu hỏi theo ngữ cảnh hội thoại | `Features/Chat/ConversationMemory.cs` |
| Bộ nhớ đệm ngữ nghĩa (không hỏi lại mô hình) | `Features/Chat/SemanticAnswerCache.cs` |
| Chip nguồn bấm được → xem nguyên văn đoạn | `Features/Chat/ChatSourceRef.cs`, `Queries/GetDocumentChunkQuery.cs` |
| Kiểm chứng bám nguồn từng mệnh đề | `Features/Chat/GroundednessChecker.cs`, `GroundednessAnalyzer.cs` |
| Chế độ Socratic (hỏi ngược thay vì trả lời thẳng) | `Features/Chat/RagPromptBuilder.cs` (`SocraticSystemPrompt`) |
| **Bảng "vì sao AI trả lời vậy"** | `Features/Chat/RetrievalExplain.cs`, `wwwroot/js/zenith.js` (`renderExplainBlock`) |
| 🆕 **Hỏi trên mọi tài liệu / cả khoá học** (ô Phạm vi) | `Features/Chat/RagRetrievalService.cs` (`Scope`, `ResolveScopeAsync`), `Controllers/ChatController.cs` (`DungPhamViAsync`), `IVectorService.SearchInDocumentsAsync` |
| 🆕 **Bộ đánh giá truy hồi**: Recall@k, MRR, độ trễ của vector · lai · lai + xếp hạng lại | `Features/Evaluation/RagEvalMetrics.cs`, `RagEvalReport.cs`, `EvalQuestionGenerator.cs`, `Background/RagEvalJob.cs`, `Controllers/AdminEvalController.cs` |
| 🆕 Thống kê bám nguồn trên câu trả lời thật | `Features/Evaluation/GroundednessStats.cs` |

## 3. Quiz

| Tính năng | Tệp chính |
|---|---|
| Sinh quiz từ tài liệu, kiểm chất lượng câu hỏi | `Features/Quizzes/Commands/GenerateQuizCommand.cs`, `QuestionQualityValidator.cs` |
| Quiz thích ứng theo năng lực | `Features/Quizzes/AdaptiveQuizEngine.cs`, `AbilityEstimator.cs` |
| Thi thử có đếm giờ + nhận xét "sai vì không biết hay không kịp" | `Features/Quizzes/MockExamRules.cs` |
| 🆕 **Đồng hồ làm bài ở máy chủ** (chống tự khai thời gian, F5 không thêm giờ) | `Features/Quizzes/ExamClock.cs`, `Domain/Entities/QuizStart.cs`, `Commands/SubmitQuizCommand.cs` |
| 🆕 Kẹp số câu / số thẻ ở máy chủ | `Common/GenerationLimits.cs` |
| Chấm bài, so khớp đáp án (kể cả điền khuyết) | `Features/Quizzes/AttemptScoring.cs`, `AnswerMatcher.cs` |
| Làm lại CHỈ câu sai | `Features/Quizzes/Commands/CreateRetryQuizCommand.cs` |
| Biến câu sai thành thẻ ghi nhớ | `Features/Quizzes/MistakeFlashcards.cs` |
| **"Vì sao mình sai?"** — giảng lại phương án đã chọn | `Features/Quizzes/MistakeCoach.cs`, `Commands/ExplainMistakeCommand.cs` |
| Hiệu chuẩn độ khó từ dữ liệu thật | `Features/Quizzes/ItemCalibration.cs`, `Background/ItemCalibrationJob.cs` |
| **Thi đấu 1-1 thời gian thực** | `Features/Quizzes/DuelRules.cs`, `Notification/DuelRoomStore.cs`, `Hubs/DuelHub.cs` |

## 4. Thẻ ghi nhớ

| Tính năng | Tệp chính |
|---|---|
| FSRS v5 (19 tham số) | `Features/Flashcards/FsrsScheduler.cs` |
| Cá nhân hoá tham số theo lịch sử người học | `Features/Flashcards/FsrsOptimizer.cs`, `Background/FsrsTrainingJob.cs` |
| Đếm thẻ đến hạn (huy hiệu trên thanh điều hướng) | `IFlashcardRepository.CountDueAsync` |
| Xuất ra Anki (TSV) | `Features/Export/ExportFormatter.cs` |

## 5. Phân tích điểm yếu

| Tính năng | Tệp chính |
|---|---|
| Thống kê theo chủ đề, mức rủi ro, mẫu hành vi | `Features/Analysis/Queries/GetWeaknessReportQuery.cs` |
| Xu hướng theo thời gian | `Features/Analysis/Queries/GetWeaknessTrendQuery.cs` |
| Ảnh chụp định kỳ để so sánh | `Background/WeaknessSnapshotJob.cs` |
| Luyện tập có mục tiêu vào chủ đề yếu | `Features/Practice/TargetedPractice.cs` |
| **Gói ôn thi** (markdown: chủ đề yếu + câu sai + ghi chú) | `Features/Export/RevisionPackBuilder.cs` |
| 🆕 (đợt 46) **Lớp bằng chứng**: lần đầu / gặp lại / làm lại trong ngày, câu gốc của bản sao, loại lượt | `Features/Analysis/LearningEvidence.cs` |
| 🆕 Mức nắm có khoảng tin cậy, 6 mức (thêm "Chưa chắc"), sức nặng bằng chứng | `Features/Analysis/MasteryEstimate.cs` |
| 🆕 Chẩn đoán 7 yếu tố (thêm "Thuộc đáp án"), hiểu nhầm theo nhãn phương án | `Features/Analysis/WeaknessDiagnosis.cs`, `DistractorNotes.cs` |
| 🆕 Đoán bừa ≠ thành thạo (kiểm định nhị thức trên câu nhanh hơn thời gian đọc) | `Features/Analysis/GuessAnalysis.cs`, `ResponseDiagnosis.cs` |
| 🆕 Tự báo độ chắc chắn từng câu (trang làm bài) | `Views/Quiz/Take.cshtml`, `SubmitQuizCommand.LamSachDoChac` |
| 🆕 Trí nhớ theo chủ đề bằng FSRS (dự báo sắp quên) | `Features/Analysis/TopicMemory.cs` |
| 🆕 Việc nên làm ngay + dự báo điểm thi | `Features/Analysis/NextBestAction.cs`, `ExamForecast.cs` |
| 🆕 Đánh giá mô hình (phát lại: AUC, LogLoss, Brier, ECE) + học sinh mô phỏng — Admin › Mô hình điểm yếu | `Features/Analysis/ModelEvaluation.cs`, `StudentSimulator.cs`, `AdminModelEvalController.cs` |

## 6. Động lực học

| Tính năng | Tệp chính |
|---|---|
| XP và cấp độ | `Domain/Common/LevelCalculator.cs` |
| Chuỗi ngày + bản đồ nhiệt | `Features/Dashboard/StudyStreak.cs` |
| **Huy hiệu (15 loại)** | `Features/Dashboard/Achievements.cs`, `AchievementsLoader.cs` |
| Bảng xếp hạng (tuần/tháng/tất cả) | `Features/Leaderboard/Queries/GetLeaderboardQuery.cs` |
| Thử thách hằng ngày (nhân đôi XP trước 12h) | `Features/Quizzes/DailyChallengeRules.cs` |
| Bầu trời sao trên nền trang | `Features/Dashboard/SkyMap.cs`, `wwwroot/js/thien-dinh.js` |
| 🆕 **"Hôm nay học gì"** + ba bước đầu tiên cho người mới | `Features/Dashboard/TodaySession.cs`, `Views/Dashboard/Index.cshtml` |

## 7. Lịch học

| Tính năng | Tệp chính |
|---|---|
| Đặt lịch cho từng bài (tài liệu / quiz / thẻ / tự ghi) | `Features/Reminders/ReminderRules.cs`, `Controllers/ReminderController.cs` |
| Hệ thống tự đề nghị lịch ôn | `Features/Reminders/PlanSuggester.cs` |
| **Lịch ôn NGƯỢC từ ngày thi** | `Features/Reminders/ExamCountdown.cs`, `Views/Reminder/Exam.cshtml` |
| Chuông thông báo đến giờ học | `Features/Notifications/NotificationRules.cs`, `Controllers/NotificationController.cs` |

## 8. Khoá học & quản trị

| Tính năng | Tệp chính |
|---|---|
| Khoá học, ghi danh, quyền đọc tài liệu/quiz của khoá | `Features/Courses/CourseRules.cs` |
| Gắn tài liệu/quiz vào khoá, tạo đề thi cuối khoá | `Controllers/AdminCourseController.cs`, `Features/Courses/CourseExamRules.cs` |
| Bảng giám sát chuyên cần của lớp | `Features/Admin/MonitorRules.cs` |
| Cảnh báo gửi tới sinh viên | `Domain/Entities/StudentAlert.cs`, `Controllers/AlertController.cs` |
| Xuất báo cáo CSV (chống CSV injection) | `Features/Admin/CsvBuilder.cs` |
| Quản lý người dùng và vai trò | `Features/Admin/AdminRules.cs`, `Views/Admin/Users.cshtml` |
| Hộp thư hỗ trợ hai chiều (thời gian thực) | `Features/Support/SupportRules.cs`, `Hubs/SupportHub.cs` |
| 🆕 Trang Đánh giá + số đo hiệu năng NF-P (p50/p95, xuất CSV) | `Views/AdminEval/Index.cshtml`, `Common/PerfStats.cs` |

## 8b. 🆕 Ra đề thi (đợt 24)

Dành cho giảng viên (tài khoản Admin). Luật nằm ở `Zenith.Application/Features/Exams/`.

| Tính năng | Tệp chính |
|---|---|
| Ngân hàng câu hỏi: 3 loại câu, 4 mức nhận thức, chủ đề, duyệt / ngừng dùng, lọc + thao tác hàng loạt | `Controllers/AdminBankController.cs`, `Features/Exams/BankRules.cs` |
| Nhập câu hỏi từ quiz AI đã sinh (bỏ câu trùng, vào trạng thái chờ duyệt) | `AdminBankController.Import`, `BankRules.FromQuizQuestion` |
| Ma trận đề: số câu theo chủ đề × mức, điểm theo mức, báo thiếu từng ô | `Features/Exams/ExamBlueprint.cs`, `Views/AdminExam/New.cshtml` |
| Đề gốc là bản chụp câu hỏi; đổi từng câu khi đề chưa có bài làm | `Domain/Entities/ExamPaper.cs`, `AdminExamController.Swap` |
| Trộn tới 24 mã đề, tất định theo hạt giống (đảo câu + đảo phương án, có câu khoá thứ tự) | `Features/Exams/ExamShuffler.cs` |
| Bản in (mỗi mã một trang, kèm bảng đáp án) và tệp Word | `Views/AdminExam/Print.cshtml`, `Infrastructure/Services/Exams/ExamDocxWriter.cs`, `Features/Exams/ExamPrintModel.cs` |
| Ca thi: mã vào thi 6 ký tự, giờ mở/đóng, theo khoá học hoặc ai có mã; đóng ngay / huỷ / gia hạn | `Features/Exams/ExamSessionRules.cs`, `Views/AdminExam/Session.cshtml` |
| Làm bài: mỗi người một mã đề, máy chủ giữ đồng hồ, lưu tự động, tự chốt khi hết giờ | `Controllers/ExamController.cs`, `wwwroot/js/exam.js`, `Features/Exams/ExamGrading.cs` |
| Bảng điểm (CSV) và xem lại bài theo đúng mã đề đã làm | `AdminExamController.Csv`, `Views/Exam/Result.cshtml` |
| Phân tích câu hỏi: độ khó p, độ phân biệt D (nhóm 27%), tương quan điểm–nhị phân, KR-20, phương án nhiễu không hoạt động | `Features/Exams/ItemAnalysis.cs`, `Views/AdminExam/Analysis.cshtml` |

## 9. Nền tảng

| Tính năng | Tệp chính |
|---|---|
| Kiến trúc sạch 4 tầng, `Result<T>`, handler đăng ký tay | `Zenith.Web/Program.cs` |
| Xác thực JWT trong cookie HttpOnly, BCrypt | `Infrastructure/Identity/`, `Middleware/JwtCookieMiddleware.cs` |
| Tiêu đề bảo mật + CSP có nonce | `Middleware/SecurityHeadersMiddleware.cs` |
| Chống CSRF trên mọi POST | `@Html.AntiForgeryToken()` + `zenithFetch` |
| Việc nền (Hangfire) | `Infrastructure/Services/Background/` |
| PWA: cài được, chạy offline một phần | `wwwroot/sw.js`, `manifest.webmanifest` |
| Tìm kiếm toàn cục (⌘K) | `Features/Search/Queries/GlobalSearchQuery.cs` |
| Trang lỗi tuỳ biến (404/500) | `Controllers/HomeController.cs`, `Views/Home/Status.cshtml` |
| Giao diện "điện ảnh", sáng/tối | `wwwroot/css/zenith-ui.css` (thành phần) + `cinema.css` (lớp đè, đợt 34–36) |
| 🆕 Hạn mức lượt AI theo ngày cho mỗi người | `Common/AiQuota.cs`, `Controllers/ZenithControllerBase.cs` (`LaActionGoiAi`) |
| 🆕 Trạng thái rỗng dùng chung · thông báo một lần ở mọi trang | `Views/Shared/_EmptyState.cshtml`, `Views/Shared/_Layout.cshtml` (`#td-flash`) |
| **Chế độ trình diễn** (gieo/dọn dữ liệu mẫu) | `Features/Demo/DemoPlan.cs`, `Infrastructure/Data/DemoSeeder.cs` |

---

## Dịch vụ ngoài đang dùng

| Dịch vụ | Dùng để | Cấu hình |
|---|---|---|
| OpenRouter (Gemini) | Sinh văn bản: quiz, thẻ, giảng bài, tóm tắt | `Gemini:ApiKey`, `Gemini:TextModel` |
| Cohere | Embed (`embed-v4.0`) + xếp hạng lại (`rerank-v3.5`) | `Cohere:ApiKey`, có bộ chặn nhịp gọi |
| Qdrant Cloud | Kho vector (gRPC 6334) | `Qdrant:Host`, `Qdrant:ApiKey` |
| Cloudinary | Lưu tệp tài liệu | `Cloudinary:*` |
| SQL Server Express | Cơ sở dữ liệu chính | `ConnectionStrings:DefaultConnection` |

---

## Kiểm thử

62 tệp test ở `Zenith.Application.Tests`, tập trung vào các lớp LUẬT thuần: FSRS, chấm điểm,
so khớp đáp án, chuỗi ngày, huy hiệu, luật khoá học, luật thi đấu, lịch ôn ngược, kịch bản dữ
liệu demo, dọn văn bản, dựng CSV, BM25, RRF, kiểm chứng bám nguồn, và từ đợt 23: độ đo đánh giá
RAG, đồng hồ làm bài, hạn mức AI, ngưỡng PDF quét, bản tóm lược, "hôm nay học gì"; đợt 24: trộn
mã đề, rút theo ma trận, chấm bài thi, phân tích câu hỏi, luật ca thi (`ExamSystemTests.cs`, 160 ca)…

Nguyên tắc: mọi quyết định nghiệp vụ phải nằm trong một hàm **không chạm cơ sở dữ liệu và
không đọc đồng hồ** (thời gian luôn là tham số), nhờ vậy test được trực tiếp, không cần mock.
