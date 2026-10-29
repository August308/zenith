using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Ba bảng cho game "Bắn Chữ": bộ thẻ, thẻ trong bộ, ván chơi.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bộ thẻ phải LƯU LẠI chứ không sinh mỗi lần vào game. Sinh lại mỗi ván thì vừa tốn token
    /// vừa bắt người học chờ 5–10 giây trước mỗi ván, và tệ nhất là mỗi ván một bộ khác nhau
    /// nên KHÔNG ĐO ĐƯỢC tiến bộ — thứ duy nhất biện minh cho việc có game trong một hệ thống
    /// học tập. Ván chơi cũng phải lưu, vì danh sách thẻ bắn trượt cuối ván là phần duy nhất
    /// nối game với lịch ôn FSRS.
    ///
    /// Triệu chứng nhìn thấy trên màn hình nếu thiếu migration này: mở /wordshooter thì mọi
    /// truy vấn ném SqlException "Invalid object name 'WordPacks'", trang trả 500.
    ///
    /// ━━ AN TOÀN DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ THÊM bảng mới, không sửa và không xoá cột nào của bảng cũ. Dữ liệu đang có không bị
    /// ảnh hưởng, và Down() bỏ đúng ba bảng vừa tạo.
    ///
    /// Thứ tự trong Down() là NGƯỢC thứ tự tạo: WordPackItems và WordShooterRuns đều tham chiếu
    /// WordPacks, nên phải bỏ hai bảng con TRƯỚC. Bỏ bảng cha trước thì SQL Server từ chối vì
    /// còn khoá ngoại trỏ tới nó.
    ///
    /// ━━ VÌ SAO WordShooterRuns DÙNG Restrict, KHÔNG Cascade ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Xoá một bộ thẻ KHÔNG được xoá lịch sử ván chơi — đó là dữ liệu học tập, và người học dọn
    /// bộ thẻ cũ không có nghĩa là muốn mất đường tiến bộ của mình. Kéo theo: bộ thẻ chỉ được ẩn
    /// (IsActive = false) chứ không xoá cứng; xoá cứng sẽ bị SQL Server chặn nếu đã có ván chơi.
    /// Đó là hành vi ĐÚNG, không phải hạn chế cần lách.
    ///
    /// Ngược lại WordPackItems dùng Cascade: thẻ không có ý nghĩa nào ngoài bộ chứa nó, và ván
    /// chơi cũ đã chép prompt/answer vào MissedJson nên không mất nội dung để hiển thị.
    ///
    /// ⚠️ Viết TAY (hộp cát không chạy được dotnet ef); Designer và snapshot sửa cùng lúc.
    /// </summary>
    public partial class WordShooter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WordPacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Request = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RawCount = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordPacks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WordPackItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WordPackId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Prompt = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Answer = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Hint = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OrderIndex = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordPackItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WordPackItems_WordPacks_WordPackId",
                        column: x => x.WordPackId,
                        principalTable: "WordPacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WordShooterRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WordPackId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Score = table.Column<int>(type: "int", nullable: false),
                    Hits = table.Column<int>(type: "int", nullable: false),
                    Misses = table.Column<int>(type: "int", nullable: false),
                    MaxLevel = table.Column<int>(type: "int", nullable: false),
                    DurationSeconds = table.Column<int>(type: "int", nullable: false),
                    IsDuel = table.Column<bool>(type: "bit", nullable: false),
                    MissedJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordShooterRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WordShooterRuns_WordPacks_WordPackId",
                        column: x => x.WordPackId,
                        principalTable: "WordPacks",
                        principalColumn: "Id",
                        // ⚠️ NoAction, KHÔNG phải ReferentialAction.Restrict — dù cấu hình EF ghi
                        // DeleteBehavior.Restrict và snapshot cũng ghi thế.
                        //
                        // EF Core TỰ quy đổi DeleteBehavior.Restrict thành ReferentialAction.NoAction
                        // khi sinh migration, nên `dotnet ef migrations add` không bao giờ sinh ra
                        // Restrict ở đây. Viết tay thành Restrict thì bộ sinh SQL của SQL Server in
                        // ra "ON DELETE RESTRICT" — một cú pháp của MySQL/PostgreSQL mà SQL Server
                        // KHÔNG có. Triệu chứng: `dotnet ef database update` chết với lỗi cú pháp
                        // gần từ 'RESTRICT', và không bảng nào được tạo.
                        //
                        // NoAction chính là hành vi mong muốn: xoá một WordPack còn ván chơi trỏ tới
                        // sẽ bị cơ sở dữ liệu từ chối. Đó là lý do bộ thẻ chỉ được ẩn, không xoá cứng.
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WordPacks_UserId_IsActive",
                table: "WordPacks",
                columns: new[] { "UserId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_WordPackItems_WordPackId_OrderIndex",
                table: "WordPackItems",
                columns: new[] { "WordPackId", "OrderIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_WordShooterRuns_UserId_CreatedAt",
                table: "WordShooterRuns",
                columns: new[] { "UserId", "CreatedAt" });

            // 🔧 (lượt soi độc lập) Chỉ mục cho CỘT KHOÁ NGOẠI. EF Core tự sinh chỉ mục này và chỉ
            // bỏ qua khi đã có một chỉ mục khác BẮT ĐẦU bằng cột đó — WordPackItems được miễn nhờ
            // (WordPackId, OrderIndex), còn bảng này chỉ có (UserId, CreatedAt) nên không phủ.
            //
            // Thiếu nó gây hai chuyện: lần `dotnet ef migrations add` kế tiếp sẽ đẻ ra một migration
            // lạ chỉ để tạo đúng chỉ mục này (dấu hiệu model lệch snapshot, rất dễ làm người sau
            // tưởng mình vừa làm sai gì), và phép kiểm khoá ngoại lúc xoá một WordPack phải quét
            // toàn bảng ván chơi.
            migrationBuilder.CreateIndex(
                name: "IX_WordShooterRuns_WordPackId",
                table: "WordShooterRuns",
                columns: new[] { "WordPackId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bảng con TRƯỚC — xem chú thích của lớp.
            migrationBuilder.DropTable(name: "WordPackItems");
            migrationBuilder.DropTable(name: "WordShooterRuns");
            migrationBuilder.DropTable(name: "WordPacks");
        }
    }
}
