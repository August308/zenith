using Xunit;
using Zenith.Application.Features.WordShooter;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Ghép thẻ game với lịch FSRS để biết thẻ nào người học đã nắm chắc.
///
/// Đây là phép ghép GẦN ĐÚNG có chủ đích (xem chú thích lớp WordShooterKnowledge). Các ca dưới
/// đây khoá đúng những chỗ mà sai sẽ có hậu quả thật: thẻ VỪA QUÊN không được coi là đã vững, và
/// mặt flashcard ngắn không được kéo cả bộ vào diện "đã vững".
/// </summary>
public class WordShooterKnowledgeTests
{
    private static WordShooterKnowledge.CardState C(
        string? front, string? back, FsrsState state = FsrsState.Review, double stability = 60)
        => new(front, back, state, stability);

    [Fact]
    public void TheOnLauVaOnDuNgayThiTinhLaDaVung()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("quang hợp", "photosynthesis") });

        Assert.True(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
        // Lấy CẢ hai mặt: không biết trước AI đặt đáp án ở mặt nào.
        Assert.True(WordShooterKnowledge.IsKnown(tap, "quang hợp"));
    }

    [Fact]
    public void GhepTheoDangDaChuanHoa()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("N  Log  N", "độ phức tạp") });
        Assert.True(WordShooterKnowledge.IsKnown(tap, "n log n"));
    }

    // ── Điều kiện "đã vững" ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(FsrsState.New)]
    [InlineData(FsrsState.Learning)]
    public void TheChuaQuaVongOnNaoThiKhongVung(FsrsState state)
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("quang hợp", "photosynthesis", state) });
        Assert.False(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
    }

    /// <summary>
    /// Relearning nghĩa là người học VỪA QUÊN thẻ này. Coi nó là "đã vững" thì game cho nó rơi
    /// nhanh hơn đúng lúc người ta cần nhiều thời gian nhất — phạt họ vì vừa quên.
    /// </summary>
    [Fact]
    public void TheVUAQUEN_KhongBaoGioTinhLaDaVung()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[]
        {
            C("quang hợp", "photosynthesis", FsrsState.Relearning, stability: 200)
        });
        Assert.False(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
    }

    [Fact]
    public void DoBenDuoiNguongThiChuaVung()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[]
        {
            C("quang hợp", "photosynthesis",
              stability: WordShooterKnowledge.MinStabilityDays - 0.1)
        });
        Assert.False(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
    }

    [Fact]
    public void DoBenDungNguongThiTinhLaVung()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[]
        {
            C("quang hợp", "photosynthesis", stability: WordShooterKnowledge.MinStabilityDays)
        });
        Assert.True(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
    }

    // ── Mặt quá ngắn ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Mặt flashcard dưới 3 ký tự gần như luôn là rác (AI cắt sai, người dùng gõ thử). Đưa vào
    /// tập thì MỌI thẻ game có đáp án một ký tự bị coi là đã vững và rơi nhanh nhất có thể.
    /// </summary>
    [Fact]
    public void MatFlashcardQuaNganKhongVaoTap()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("n", "x") });
        Assert.Empty(tap);
        Assert.False(WordShooterKnowledge.IsKnown(tap, "n"));
    }

    [Fact]
    public void DapAnGameQuaNganKhongBaoGioTinhLaVung()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("số phần tử", "n log n") });
        // "n" ngắn hơn 3 ký tự ⇒ không tra, dù tập có chứa gì.
        Assert.False(WordShooterKnowledge.IsKnown(tap, "n"));
    }

    // ── Biên ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void KhongCoFlashcardNaoThiTapRong()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(Array.Empty<WordShooterKnowledge.CardState>());
        Assert.Empty(tap);
        Assert.False(WordShooterKnowledge.IsKnown(tap, "photosynthesis"));
    }

    [Fact]
    public void MatNullKhongLamNem()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C(null, null) });
        Assert.Empty(tap);
    }

    [Fact]
    public void DapAnNullVaRongTraVeFalse()
    {
        var tap = WordShooterKnowledge.BuildKnownSet(new[] { C("quang hợp", "photosynthesis") });
        Assert.False(WordShooterKnowledge.IsKnown(tap, null));
        Assert.False(WordShooterKnowledge.IsKnown(tap, "   "));
    }
}
