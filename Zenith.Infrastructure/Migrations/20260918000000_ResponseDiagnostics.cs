using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) DỮ LIỆU ĐỂ CHẨN ĐOÁN, và một dấu phiên bản để chặn cộng XP hai lần.
    ///
    /// ━━ BA CỘT, BA LÝ DO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// • QuizAttempts.RanOutOfTime — giá trị này vốn đã được tính lúc nộp rồi vứt đi, nên câu
    ///   CHƯA KỊP LÀM bị phân tích điểm yếu ghi nhận thành "không biết". Lưu lại thì mới tách
    ///   được "sai vì không biết" khỏi "sai vì không kịp".
    /// • QuizAttempts.QuestionTimingsJson — thời gian làm từng câu. Không có nó thì dấu hiệu
    ///   duy nhất về sự cẩu thả là một luật thô thiển ở mức CẢ BÀI ("dưới 45 giây"), không
    ///   bắt được người vừa suy nghĩ thật vừa bấm bừa vài câu.
    /// • Users.RowVersion — dấu phiên bản dòng. XP đang được cộng theo kiểu đọc–sửa–ghi, nên
    ///   hai lần nộp cùng lúc là mất XP hoặc nhân đôi phần thưởng. Xem chú thích ở User.cs.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Hai cột trên QuizAttempts đều nullable hoặc có mặc định, nên mọi lượt làm bài cũ vẫn
    /// hợp lệ: RanOutOfTime = 0 (không hết giờ) và QuestionTimingsJson = NULL (không có số
    /// liệu thời gian ⇒ phần chẩn đoán tự bỏ qua, KHÔNG được hiểu là "0 giây").
    /// Cột rowversion do SQL Server tự sinh, không cần giá trị mặc định và không đụng dữ liệu cũ.
    ///
    /// ⚠️ Viết TAY (hộp cát không có dotnet ef); Designer và snapshot sinh cùng lúc.
    /// </summary>
    public partial class ResponseDiagnostics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RanOutOfTime",
                table: "QuizAttempts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "QuestionTimingsJson",
                table: "QuizAttempts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Users",
                type: "rowversion",
                rowVersion: true,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "RowVersion", table: "Users");
            migrationBuilder.DropColumn(name: "QuestionTimingsJson", table: "QuizAttempts");
            migrationBuilder.DropColumn(name: "RanOutOfTime", table: "QuizAttempts");
        }
    }
}
