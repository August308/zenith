using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Migration cho sáu tính năng của đợt 5.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   cd Zenith.Web
    ///   dotnet ef database update --project ../Zenith.Infrastructure --startup-project .
    ///
    /// ━━ NỘI DUNG: MỘT BẢNG MỚI + BẢY CỘT, TẤT CẢ ĐỀU AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━
    ///
    /// ① BẢNG DocumentNotes — ghi chú và tô sáng trong trình đọc.
    ///    Xem DocumentNote để biết vì sao neo theo ChunkIndex chứ không theo offset ký tự.
    ///
    /// ② Questions.CalibratedDifficulty / CalibrationSampleSize / CalibratedAt
    ///    Độ khó HỌC TỪ DỮ LIỆU THẬT theo mô hình Rasch, thay cho con số AI tự nhận định.
    ///    Xem ItemCalibration. Hai cột nullable + một cột int mặc định 0.
    ///
    /// ③ Quizzes.IsMockExam / TimeLimitSeconds — đề thi thử tổng hợp có đếm ngược.
    ///
    /// ④ ChatSessions.IsSocratic — chế độ hỏi ngược dẫn dắt, chốt ở mức phiên.
    ///
    /// ⑤ ChatMessages.GroundednessJson — kết quả kiểm chứng từng mệnh đề có bám nguồn không.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ THÊM, không xoá và không đổi kiểu cột nào đang có. Mọi cột thêm vào bảng đã tồn tại
    /// đều nullable HOẶC có giá trị mặc định, nên mọi bản ghi hiện có vẫn hợp lệ ngay sau khi
    /// chạy, và hành vi hệ thống không đổi cho tới khi người dùng thực sự bật tính năng mới.
    ///
    /// ━━ VÌ SAO DocumentNotes DÙNG NoAction CHO KHOÁ NGOẠI Users ━━━━━━━━━━━━━━━━━━━━━━━
    /// Nếu cả hai đường Users → DocumentNotes và Users → Documents → DocumentNotes cùng
    /// CASCADE thì SQL Server TỪ CHỐI tạo bảng với lỗi "may cause cycles or multiple cascade
    /// paths". Đây là lỗi chỉ xuất hiện lúc chạy migration trên máy thật, nhìn mã C# không
    /// thấy được — nên phải chọn NoAction ngay từ đầu. Xoá tài liệu vẫn kéo theo ghi chú
    /// (đúng ý muốn); xoá tài khoản thì đi qua đường Documents.
    /// </summary>
    public partial class NotesCalibrationMockExamSocratic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── ② Hiệu chuẩn độ khó câu hỏi ──────────────────────────────────────────────
            migrationBuilder.AddColumn<DateTime>(
                name: "CalibratedAt",
                table: "Questions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "CalibratedDifficulty",
                table: "Questions",
                type: "float",
                nullable: true);

            // Không nullable nhưng CÓ defaultValue: bắt buộc, nếu không SQL Server từ chối
            // thêm cột NOT NULL vào bảng đã có dữ liệu.
            migrationBuilder.AddColumn<int>(
                name: "CalibrationSampleSize",
                table: "Questions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // ── ③ Đề thi thử ─────────────────────────────────────────────────────────────
            migrationBuilder.AddColumn<bool>(
                name: "IsMockExam",
                table: "Quizzes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TimeLimitSeconds",
                table: "Quizzes",
                type: "int",
                nullable: true);

            // ── ④ Chế độ Socratic ────────────────────────────────────────────────────────
            migrationBuilder.AddColumn<bool>(
                name: "IsSocratic",
                table: "ChatSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // ── ⑤ Kiểm chứng bám nguồn ───────────────────────────────────────────────────
            migrationBuilder.AddColumn<string>(
                name: "GroundednessJson",
                table: "ChatMessages",
                type: "nvarchar(max)",
                nullable: true);

            // ── ① Bảng ghi chú tài liệu ──────────────────────────────────────────────────
            migrationBuilder.CreateTable(
                name: "DocumentNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChunkIndex = table.Column<int>(type: "int", nullable: false),
                    SelectedText = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ColorTag = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentNotes_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentNotes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentNotes_DocumentId",
                table: "DocumentNotes",
                column: "DocumentId");

            // Chỉ mục ghép phục vụ truy vấn nóng nhất: mọi ghi chú của MỘT người trên MỘT tài
            // liệu, sắp theo đoạn — đúng thứ trình đọc cần mỗi lần mở trang.
            migrationBuilder.CreateIndex(
                name: "IX_DocumentNotes_UserId_DocumentId_ChunkIndex",
                table: "DocumentNotes",
                columns: new[] { "UserId", "DocumentId", "ChunkIndex" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Xoá bảng TRƯỚC, vì nó phụ thuộc vào Documents và Users.
            migrationBuilder.DropTable(name: "DocumentNotes");

            migrationBuilder.DropColumn(name: "GroundednessJson",      table: "ChatMessages");
            migrationBuilder.DropColumn(name: "IsSocratic",            table: "ChatSessions");
            migrationBuilder.DropColumn(name: "TimeLimitSeconds",      table: "Quizzes");
            migrationBuilder.DropColumn(name: "IsMockExam",            table: "Quizzes");
            migrationBuilder.DropColumn(name: "CalibrationSampleSize", table: "Questions");
            migrationBuilder.DropColumn(name: "CalibratedDifficulty",  table: "Questions");
            migrationBuilder.DropColumn(name: "CalibratedAt",          table: "Questions");
        }
    }
}
