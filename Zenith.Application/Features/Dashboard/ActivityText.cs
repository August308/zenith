namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Đổi mã hành động trong UserActivityLog thành CÂU người đọc được.
///
/// Trước đây mục "Hoạt động gần đây" in thẳng mã lưu trữ — "UploadDoc:9962f7c4-e9ac-…". Ảnh
/// chụp màn hình cho thấy đúng chuỗi GUID đó trên Dashboard: người dùng thấy nó sẽ nghĩ hệ
/// thống đang hỏng. Mã hành động là định dạng LƯU TRỮ (StudyStreak, FsrsOptimizer đọc tiền
/// tố của nó), không phải định dạng HIỂN THỊ — nên dịch ở tầng này, không sửa cách ghi log.
/// </summary>
public static class ActivityText
{
    public sealed record Line(string Icon, string Text);

    public static Line Describe(string? action, IReadOnlyDictionary<Guid, string>? docTitles, IReadOnlyDictionary<Guid, string>? quizTitles)
    {
        if (string.IsNullOrWhiteSpace(action)) return new("📌", "Hoạt động");
        var phan = action.Split(':');
        var ma = phan[0];
        string Ten(IReadOnlyDictionary<Guid, string>? bang, int i, string macDinh)
            => phan.Length > i && Guid.TryParse(phan[i], out var id) && bang != null && bang.TryGetValue(id, out var t)
                ? $"“{t}”" : macDinh;

        return ma switch
        {
            "UploadDoc"      => new("📄", $"Tải lên tài liệu {Ten(docTitles, 1, "mới")}"),
            "SubmitQuiz"     => new("🧠", $"Làm quiz {Ten(quizTitles, 1, "")}".TrimEnd()
                                        + (phan.Length > 2 && int.TryParse(phan[2], out var d) ? $" · {d} điểm" : "")),
            "GenerateQuiz"   => new("⚡", $"Tạo quiz {Ten(quizTitles, 1, "mới")}"),
            "MockExam"       => new("⏳", "Tạo đề thi thử"),
            "TargetedQuiz"   => new("🎯", "Tạo bài luyện chủ đề yếu"),
            "TargetedFlashcards" => new("🗂", "Tạo thẻ ôn chủ đề yếu"),
            // 🆕 (2026-12-02, đợt 47) Ba mã đã nằm trong danh sách hành động học (StudyStreak) nên hiện ở "Gần đây", nhưng
            // chưa có câu dịch ⇒ Tổng quan in thẳng "RetryQuiz" (thấy khi chạy thử trên web thật).
            "RetryQuiz"      => new("🔁", "Làm lại các câu đã sai"),
            "MistakeFlashcards"   => new("🗂", "Biến câu sai thành thẻ ghi nhớ"),
            "SelectionFlashcards" => new("🗂", "Tạo thẻ từ đoạn đã bôi đen"),
            "GenerateFlashcards" => new("🗂", "Tạo flashcard từ tài liệu"),
            "DailyChallenge" => new("🎯", "Nhận thử thách hôm nay"),
            "ReviewFlashcard"=> new("🗂", "Ôn một thẻ ghi nhớ"),
            "RagChat"        => new("💬", "Hỏi đáp với tài liệu"),
            "TutorLesson"    => new("🎓", "Học với gia sư AI"),            // 🆕 (2026-10-21, đợt 26)
            "ReprocessDoc"   => new("🔁", "Xử lý lại tài liệu"),
            "Login"          => new("🔑", "Đăng nhập"),
            "Register"       => new("✨", "Tạo tài khoản"),
            "UpdateProfile"  => new("👤", "Cập nhật hồ sơ"),
            _                => new("📌", ma)   // mã chưa biết: vẫn hơn in cả GUID
        };
    }
}
