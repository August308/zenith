using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-01) Migration cho hai nâng cấp lớn:
    ///
    ///   ① FSRS v5 cho flashcard (thay SM-2) — bảng Flashcards thêm 5 cột trạng thái trí nhớ.
    ///   ② Quiz thích ứng — bảng Questions thêm mức khó từng câu, bảng Quizzes thêm 2 cột
    ///      cấu hình chế độ thích ứng.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// KHÔNG xoá và KHÔNG đổi kiểu cột nào đang có. Mọi cột thêm mới đều có giá trị mặc định,
    /// nên dữ liệu cũ vẫn hợp lệ ngay sau khi chạy:
    ///   • Flashcard cũ: Stability = 0 nghĩa là "chưa có trạng thái FSRS". Lần ôn kế tiếp,
    ///     FsrsScheduler.FromLegacySm2 sẽ quy đổi từ Interval + EaseFactor cũ nên người học
    ///     KHÔNG mất tiến độ. Xem chú thích trong Flashcard.cs.
    ///   • Question cũ: DifficultyLevel = 2 (trung bình) — hợp lý vì trước đây độ khó chỉ đặt
    ///     ở cấp cả bài và mặc định là trung bình.
    ///   • Quiz cũ: IsAdaptive = 0 ⇒ giữ nguyên hành vi làm bài tuần tự như trước.
    ///
    /// Down() xoá đúng 8 cột vừa thêm, đưa lược đồ về trạng thái trước — quay lui được sạch sẽ.
    /// </summary>
    public partial class FsrsAndAdaptiveQuiz : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── ① FSRS v5 ────────────────────────────────────────────────────────────────

            migrationBuilder.AddColumn<double>(
                name: "Stability",
                table: "Flashcards",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "Difficulty",
                table: "Flashcards",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<int>(
                name: "State",
                table: "Flashcards",
                type: "int",
                nullable: false,
                defaultValue: 0);          // FsrsState.New

            // Nullable CÓ CHỦ ĐÍCH: null = "chưa từng ôn". Nếu để không-null và điền mặc định
            // một mốc thời gian nào đó thì FSRS sẽ tính ra một khoảng "đã trôi qua" bịa đặt và
            // suy ra xác suất còn nhớ sai hoàn toàn ngay ở lần ôn đầu tiên.
            migrationBuilder.AddColumn<DateTime>(
                name: "LastReviewAt",
                table: "Flashcards",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Lapses",
                table: "Flashcards",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // ── ② Quiz thích ứng ─────────────────────────────────────────────────────────

            migrationBuilder.AddColumn<int>(
                name: "DifficultyLevel",
                table: "Questions",
                type: "int",
                nullable: false,
                defaultValue: 2);          // 2 = Trung bình

            migrationBuilder.AddColumn<bool>(
                name: "IsAdaptive",
                table: "Quizzes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AdaptiveLength",
                table: "Quizzes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // ── Ghi chú: KHÔNG cần thêm chỉ mục nào ──────────────────────────────────────
            // Biểu đồ xu hướng mới (WeaknessSnapshotRepository.GetHistoryAsync) lọc theo UserId
            // rồi sắp theo SnapshotDate — đúng bằng chỉ mục IX_WeaknessSnapshots_UserId_SnapshotDate
            // đã được tạo từ migration InitialCreate. Đã kiểm tra để không tạo trùng (tạo trùng
            // tên chỉ mục sẽ làm `database update` thất bại giữa chừng).
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AdaptiveLength",  table: "Quizzes");
            migrationBuilder.DropColumn(name: "IsAdaptive",      table: "Quizzes");
            migrationBuilder.DropColumn(name: "DifficultyLevel", table: "Questions");

            migrationBuilder.DropColumn(name: "Lapses",       table: "Flashcards");
            migrationBuilder.DropColumn(name: "LastReviewAt", table: "Flashcards");
            migrationBuilder.DropColumn(name: "State",        table: "Flashcards");
            migrationBuilder.DropColumn(name: "Difficulty",   table: "Flashcards");
            migrationBuilder.DropColumn(name: "Stability",    table: "Flashcards");
        }
    }
}
