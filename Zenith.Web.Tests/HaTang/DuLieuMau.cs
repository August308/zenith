using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Dữ liệu mẫu dùng chung.
///
/// Sinh viên A có ĐỦ mọi loại dữ liệu (tài liệu, quiz, lượt làm, thẻ, phiên chat, ghi chú, nhắc học, bộ chữ,
/// hỗ trợ, ca chữa điểm yếu…) và mọi chuỗi văn bản của A đều gắn <see cref="Dau"/>. Nhờ dấu này, test IDOR
/// chỉ cần tìm chuỗi trong phản hồi là biết dữ liệu của A có lọt sang người khác hay không — không phải
/// đoán từng trang hiển thị trường nào.
/// </summary>
public sealed class DuLieuMau
{
    public const string Dau = "ZZBIMATCUAAZZ";

    public User A { get; private init; } = null!;
    public User Admin { get; private init; } = null!;
    public Guid TaiLieuA { get; private init; }
    public Guid QuizA { get; private init; }
    public Guid LuotLamA { get; private init; }
    public Guid CaChuaA { get; private init; }

    /// <summary>ID các bản ghi của A theo loại (tối đa 2 mỗi loại) — dùng để thử từng tham số Guid.</summary>
    public Dictionary<string, List<Guid>> IdCuaA { get; } = new();
    public HashSet<Guid> TatCaIdA => IdCuaA.SelectMany(k => k.Value).ToHashSet();

    public static async Task<DuLieuMau> GieoAsync(IServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var a = new User { FullName = "Sinh Viên A " + Dau, Email = "a@test.local", PasswordHash = hasher.Hash("x"), Role = UserRole.Student, RowVersion = new byte[8] };
        var admin = new User { FullName = "Quản trị", Email = "quantri@test.local", PasswordHash = hasher.Hash("x"), Role = UserRole.Admin, RowVersion = new byte[8] };
        db.Users.AddRange(a, admin);
        await db.SaveChangesAsync();

        // DemoSeeder là bộ dữ liệu demo thật của app (tài liệu, quiz 200 câu đã làm, thẻ, điểm yếu…):
        // dùng lại để test chạy trên dữ liệu giống hệt lúc demo, không phải bộ dữ liệu tự chế thiếu trường.
        await DemoSeeder.SeedAsync(db, a.Id, DateTime.UtcNow);
        var doc = await db.Documents.FirstAsync(x => x.UserId == a.Id);
        var quiz = await db.Quizzes.FirstAsync(x => x.UserId == a.Id);

        // Các loại dữ liệu DemoSeeder không gieo.
        var phien = new ChatSession { UserId = a.Id, DocumentId = doc.Id, Title = "Phiên chat " + Dau, TotalMessages = 2, LastActiveAt = DateTime.UtcNow };
        db.ChatSessions.Add(phien);
        await db.SaveChangesAsync();
        db.ChatMessages.AddRange(
            new ChatMessage { SessionId = phien.Id, Role = MessageRole.User, Content = "Câu hỏi " + Dau },
            new ChatMessage { SessionId = phien.Id, Role = MessageRole.Assistant, Content = "Trả lời " + Dau });
        db.DocumentNotes.Add(new DocumentNote { UserId = a.Id, DocumentId = doc.Id, ChunkIndex = 0, SelectedText = "Đoạn chọn " + Dau, Content = "Ghi chú " + Dau });
        db.StudyReminders.Add(new StudyReminder { UserId = a.Id, Title = "Nhắc " + Dau, DueAtUtc = DateTime.UtcNow.AddDays(1), Note = "ghi chú " + Dau });
        var bo = new WordPack { UserId = a.Id, DocumentId = doc.Id, Name = "Bộ " + Dau, RawCount = 12, IsActive = true };
        for (var i = 0; i < 12; i++) bo.Items.Add(new WordPackItem { Prompt = "Gợi ý " + i + " " + Dau, Answer = "dapan" + i, OrderIndex = i });
        db.WordPacks.Add(bo);
        await db.SaveChangesAsync();
        db.WordShooterRuns.Add(new WordShooterRun { UserId = a.Id, WordPackId = bo.Id, Score = 10, MissedJson = "[\"" + Dau + "\"]" });
        var hoTro = new SupportThread { UserId = a.Id, Subject = "Hỗ trợ " + Dau };
        db.SupportThreads.Add(hoTro);
        await db.SaveChangesAsync();
        db.SupportMessages.Add(new SupportMessage { ThreadId = hoTro.Id, SenderId = a.Id, Body = "Nội dung " + Dau });
        var ca = new WeaknessCase { UserId = a.Id, Topic = "Chủ đề " + Dau, DocumentId = doc.Id, PoolQuizId = quiz.Id, LessonText = "Bài " + Dau, Stage = 1 };
        db.WeaknessCases.Add(ca);
        db.QuizStarts.Add(new QuizStart { UserId = a.Id, QuizId = quiz.Id });
        await db.SaveChangesAsync();

        // Gắn dấu vào văn bản DemoSeeder tạo.
        foreach (var d in db.Documents.Where(x => x.UserId == a.Id)) { d.Title += " " + Dau; d.Summary = (d.Summary ?? "") + " " + Dau; }
        foreach (var q in db.Quizzes.Where(x => x.UserId == a.Id)) q.Title += " " + Dau;
        foreach (var f in db.Flashcards.Where(x => x.UserId == a.Id)) f.Front += " " + Dau;
        var docIds = await db.Documents.Where(x => x.UserId == a.Id).Select(x => x.Id).ToListAsync();
        foreach (var ch in db.DocumentChunks.Where(x => docIds.Contains(x.DocumentId))) ch.Content += " " + Dau;
        var quizIds = await db.Quizzes.Where(x => x.UserId == a.Id).Select(x => x.Id).ToListAsync();
        foreach (var cau in db.Questions.Where(x => quizIds.Contains(x.QuizId))) cau.Content += " " + Dau;
        await db.SaveChangesAsync();

        var luot = await db.QuizAttempts.Where(x => x.UserId == a.Id).OrderByDescending(x => x.CompletedAt).Select(x => x.Id).FirstAsync();
        var mau = new DuLieuMau { A = a, Admin = admin, TaiLieuA = doc.Id, QuizA = quiz.Id, LuotLamA = luot, CaChuaA = ca.Id };

        void Them(string loai, IEnumerable<Guid> ds) => mau.IdCuaA[loai] = ds.Take(2).ToList();
        Them("document", docIds);
        Them("chunk", db.DocumentChunks.Where(x => docIds.Contains(x.DocumentId)).Select(x => x.Id));
        Them("quiz", quizIds);
        Them("question", db.Questions.Where(x => quizIds.Contains(x.QuizId)).Select(x => x.Id));
        Them("attempt", db.QuizAttempts.Where(x => x.UserId == a.Id).OrderByDescending(x => x.CompletedAt).Select(x => x.Id));
        Them("flashcard", db.Flashcards.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("session", db.ChatSessions.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("message", db.ChatMessages.Where(x => x.SessionId == phien.Id).Select(x => x.Id));
        Them("note", db.DocumentNotes.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("reminder", db.StudyReminders.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("pack", db.WordPacks.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("packitem", db.WordPackItems.Where(x => x.WordPackId == bo.Id).Select(x => x.Id));
        Them("run", db.WordShooterRuns.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("thread", db.SupportThreads.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("case", db.WeaknessCases.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("snapshot", db.WeaknessSnapshots.Where(x => x.UserId == a.Id).Select(x => x.Id));
        Them("user", new[] { a.Id });
        return mau;
    }
}
