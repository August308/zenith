using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Test cho ba lỗ nền móng được vá ở đợt 23: đồng hồ làm bài ở máy chủ,
/// chặn số câu / số thẻ ở máy chủ, và hạn mức AI theo ngày.
///
/// Cả ba đều là luật mà trước đó CHỈ tồn tại ở phía trình duyệt (hoặc không tồn tại) — nên các
/// test ở đây tập trung vào đúng những đầu vào mà một request gửi tay sẽ đưa tới.
/// </summary>
public class ExamClockTests
{
    private static readonly DateTime T0 = new(2026, 10, 7, 2, 0, 0, DateTimeKind.Utc);
    private const int BaMuoiPhut = 1800;

    // ── ① lúc mở trang ──────────────────────────────────────────────────────────────

    [Fact]
    public void Mo_ChuaCoMoc_BatDauMoi()
        => Assert.Equal(ExamClock.OpenAction.StartFresh, ExamClock.OnOpen(null, T0, BaMuoiPhut, isFirstQuestion: true));

    [Fact]
    public void Mo_CauGiuaBaiMaChuaCoMoc_VanBatDauMoi()
        // Mở thẳng URL câu 5 khi chưa từng mở câu 1: phải có mốc để tính, không thể để trống.
        => Assert.Equal(ExamClock.OpenAction.StartFresh, ExamClock.OnOpen(null, T0, BaMuoiPhut, isFirstQuestion: false));

    [Fact]
    public void Mo_LaiCauDauKhiConGio_LamTiep_KhongDuocThemGio()
    {
        // Đây chính là lỗ hổng "tải lại trang là đồng hồ về đầu".
        var hanhDong = ExamClock.OnOpen(T0, T0.AddMinutes(29), BaMuoiPhut, isFirstQuestion: true);
        Assert.Equal(ExamClock.OpenAction.Resume, hanhDong);
    }

    [Fact]
    public void Mo_LaiCauDauKhiDaHetGio_BatDauLuotMoi()
        => Assert.Equal(ExamClock.OpenAction.StartFresh,
            ExamClock.OnOpen(T0, T0.AddMinutes(50), BaMuoiPhut, isFirstQuestion: true));

    [Fact]
    public void Mo_CauGiuaBaiKhiDaHetGio_GiuMocCu_DeTrangTuNop()
    {
        // Cho bắt đầu mới ở đây thì chỉ cần mở thẳng URL câu 5 là có thêm một lượt đồng hồ.
        var hanhDong = ExamClock.OnOpen(T0, T0.AddMinutes(50), BaMuoiPhut, isFirstQuestion: false);
        Assert.Equal(ExamClock.OpenAction.Resume, hanhDong);
    }

    [Theory]
    [InlineData(179, ExamClock.OpenAction.Resume)]       // 2 giờ 59 phút: còn đang làm dở
    [InlineData(181, ExamClock.OpenAction.StartFresh)]   // quá 3 giờ: coi như đã bỏ
    public void Mo_QuizKhongGioiHan_BoQuaBaTiengThiBatDauMoi(int phut, ExamClock.OpenAction mongDoi)
        => Assert.Equal(mongDoi, ExamClock.OnOpen(T0, T0.AddMinutes(phut), null, isFirstQuestion: true));

    // ── ② khoảng đã trôi ────────────────────────────────────────────────────────────

    [Fact]
    public void DaTroi_KhongBaoGioAm_KhiDongHoMayChuBiChinhLui()
        => Assert.Equal(0, ExamClock.ElapsedSeconds(T0, T0.AddMinutes(-5)));

    [Fact]
    public void DaTroi_KhoangCucLon_KhongTran()
        => Assert.True(ExamClock.ElapsedSeconds(DateTime.MinValue, DateTime.MaxValue) > 0);

    // ── ③ lúc nộp ───────────────────────────────────────────────────────────────────

    [Fact]
    public void Nop_CoMocMayChu_BoQuaHoanToanSoTrinhDuyetKhai()
    {
        // Request gửi tay: "tôi làm xong trong 5 giây". Máy chủ đo được 10 phút.
        var kq = ExamClock.Resolve(T0, T0.AddMinutes(10), BaMuoiPhut, clientSeconds: 5, clientSaysTimeout: false);

        Assert.Equal(600, kq.TimeTakenSeconds);
        Assert.False(kq.RanOutOfTime);
        Assert.True(kq.FromServerClock);
    }

    [Fact]
    public void Nop_TuNopDungLucHetGio_LaHetGio()
    {
        var kq = ExamClock.Resolve(T0, T0.AddSeconds(BaMuoiPhut + 2), BaMuoiPhut, BaMuoiPhut, clientSaysTimeout: true);

        Assert.True(kq.RanOutOfTime);
        Assert.Equal(BaMuoiPhut, kq.TimeTakenSeconds);
    }

    [Fact]
    public void Nop_KhaiHetGioNhungMayChuThayConNhieuGio_KhongTin()
    {
        // Tự khai RanOutOfTime = true để nhận lời khuyên nhẹ nhàng "vấn đề của bạn là tốc độ".
        var kq = ExamClock.Resolve(T0, T0.AddMinutes(5), BaMuoiPhut, BaMuoiPhut, clientSaysTimeout: true);
        Assert.False(kq.RanOutOfTime);
    }

    [Fact]
    public void Nop_TreQuaDungSai_BiGanHetGio_VaThoiGianKhongVuotGioiHan()
    {
        // Bỏ qua đồng hồ trình duyệt, nộp trễ 10 phút mà không khai gì.
        var kq = ExamClock.Resolve(T0, T0.AddMinutes(40), BaMuoiPhut, clientSeconds: 60, clientSaysTimeout: false);

        Assert.True(kq.RanOutOfTime);
        Assert.Equal(BaMuoiPhut, kq.TimeTakenSeconds);
    }

    [Fact]
    public void Nop_TrongKhoangDungSai_KhongKhaiHetGio_KhongBiGan()
    {
        // Nộp tay ở giây cuối, request tới máy chủ trễ 10 giây: không phải gian lận.
        var kq = ExamClock.Resolve(T0, T0.AddSeconds(BaMuoiPhut + 10), BaMuoiPhut, 0, clientSaysTimeout: false);
        Assert.False(kq.RanOutOfTime);
    }

    [Fact]
    public void Nop_QuizKhongGioiHan_KhongBaoGioHetGio_VaBiChanBaTieng()
    {
        var kq = ExamClock.Resolve(T0, T0.AddHours(9), null, clientSeconds: 12, clientSaysTimeout: true);

        Assert.False(kq.RanOutOfTime);
        Assert.Equal(ExamClock.UntimedStaleSeconds, kq.TimeTakenSeconds);
    }

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(600, 600)]
    [InlineData(999_999, BaMuoiPhut)]
    public void Nop_KhongCoMoc_DungSoKhaiNhungKep(int khai, int ghiNhan)
    {
        var kq = ExamClock.Resolve(null, T0, BaMuoiPhut, khai, clientSaysTimeout: false);

        Assert.Equal(ghiNhan, kq.TimeTakenSeconds);
        Assert.False(kq.FromServerClock);
    }

    [Fact]
    public void Nop_KhongCoMoc_GiuLuatCuChoCoHetGio()
    {
        Assert.True(ExamClock.Resolve(null, T0, BaMuoiPhut, BaMuoiPhut - 3, clientSaysTimeout: true).RanOutOfTime);
        Assert.False(ExamClock.Resolve(null, T0, BaMuoiPhut, 300, clientSaysTimeout: true).RanOutOfTime);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GioiHanKhongDuong_CoiNhuKhongGioiHan(int gioiHan)
    {
        var kq = ExamClock.Resolve(T0, T0.AddMinutes(10), gioiHan, 0, clientSaysTimeout: true);
        Assert.False(kq.RanOutOfTime);
        Assert.Equal(600, kq.TimeTakenSeconds);
    }
}

public class GenerationLimitsTests
{
    [Theory]
    [InlineData(5000, GenerationLimits.MaxQuizQuestions)]       // request gửi tay
    [InlineData(1, GenerationLimits.MinQuizQuestions)]
    [InlineData(0, GenerationLimits.DefaultQuizQuestions)]      // trường bỏ trống
    [InlineData(-7, GenerationLimits.DefaultQuizQuestions)]
    [InlineData(int.MaxValue, GenerationLimits.MaxQuizQuestions)]
    [InlineData(int.MinValue, GenerationLimits.DefaultQuizQuestions)]
    [InlineData(12, 12)]
    public void SoCauHoi_BiKep(int xin, int duoc)
        => Assert.Equal(duoc, GenerationLimits.ClampQuizQuestions(xin));

    [Theory]
    [InlineData(5000, GenerationLimits.MaxFlashcards)]
    [InlineData(2, GenerationLimits.MinFlashcards)]
    [InlineData(0, GenerationLimits.DefaultFlashcards)]
    [InlineData(25, 25)]
    public void SoThe_BiKep(int xin, int duoc)
        => Assert.Equal(duoc, GenerationLimits.ClampFlashcards(xin));

    [Fact]
    public void TranSoCau_KhopTranKhoCauHoiThichUng()
    {
        // AdaptiveQuizEngine.PoolSizeFor tự kẹp ở 30. Nâng MaxQuizQuestions mà quên bên đó thì
        // bài thích ứng dài nhất có kho NHỎ HƠN số câu phải làm.
        Assert.True(AdaptiveQuizEngine.PoolSizeFor(GenerationLimits.MaxQuizQuestions) >= GenerationLimits.MaxQuizQuestions);
        Assert.Equal(AdaptiveQuizEngine.PoolSizeFor(GenerationLimits.MaxQuizQuestions),
                     AdaptiveQuizEngine.PoolSizeFor(GenerationLimits.MaxQuizQuestions + 100));
    }

    [Fact]
    public void MacDinh_NamTrongKhoang()
    {
        Assert.InRange(GenerationLimits.DefaultQuizQuestions, GenerationLimits.MinQuizQuestions, GenerationLimits.MaxQuizQuestions);
        Assert.InRange(GenerationLimits.DefaultFlashcards, GenerationLimits.MinFlashcards, GenerationLimits.MaxFlashcards);
    }
}

public class AiQuotaTests
{
    // 17:30 UTC = 00:30 hôm sau giờ Việt Nam.
    private static readonly DateTime TruocNuaDemVn = new(2026, 10, 7, 16, 59, 0, DateTimeKind.Utc);   // 23:59 ngày 07
    private static readonly DateTime SauNuaDemVn   = new(2026, 10, 7, 17, 1, 0, DateTimeKind.Utc);    // 00:01 ngày 08

    [Theory]
    [InlineData(null, AiQuotaRules.DefaultDailyLimit)]
    [InlineData("", AiQuotaRules.DefaultDailyLimit)]
    [InlineData("abc", AiQuotaRules.DefaultDailyLimit)]
    [InlineData("-5", AiQuotaRules.DefaultDailyLimit)]    // hỏng theo hướng CÓ chặn
    [InlineData("0", 0)]                                  // phải ghi rõ 0 mới tắt
    [InlineData("50", 50)]
    public void DocCauHinh(string? cauHinh, int mongDoi)
        => Assert.Equal(mongDoi, AiQuotaRules.ResolveLimit(cauHinh));

    [Fact]
    public void Ngay_TinhTheoGioVietNam_KhongTheoUtc()
    {
        Assert.Equal(new DateOnly(2026, 10, 7), AiQuotaRules.DayOf(TruocNuaDemVn));
        Assert.Equal(new DateOnly(2026, 10, 8), AiQuotaRules.DayOf(SauNuaDemVn));
    }

    [Fact]
    public void DungDenTran_ThiBiTuChoi_VaLuotBiTuChoiKhongTinh()
    {
        var hanMuc = new AiDailyQuota(3);
        var nguoi = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        var thuBa = hanMuc.TryConsume(nguoi, TruocNuaDemVn);
        Assert.True(thuBa.Allowed);
        Assert.Equal(3, thuBa.Used);

        var thuTu = hanMuc.TryConsume(nguoi, TruocNuaDemVn);
        Assert.False(thuTu.Allowed);
        Assert.Equal(3, thuTu.Used);
        Assert.Equal(3, hanMuc.UsedToday(nguoi, TruocNuaDemVn));
    }

    [Fact]
    public void SangNgayMoiGioVietNam_HanMucLamMoi()
    {
        var hanMuc = new AiDailyQuota(1);
        var nguoi = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        Assert.False(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);

        Assert.True(hanMuc.TryConsume(nguoi, SauNuaDemVn).Allowed);
        Assert.Equal(1, hanMuc.UsedToday(nguoi, SauNuaDemVn));
    }

    [Fact]
    public void MoiNguoiMotBoDem()
    {
        var hanMuc = new AiDailyQuota(1);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(a, TruocNuaDemVn).Allowed);
        Assert.True(hanMuc.TryConsume(b, TruocNuaDemVn).Allowed);
        Assert.False(hanMuc.TryConsume(a, TruocNuaDemVn).Allowed);
    }

    [Fact]
    public void GioiHanKhong_NghiaLaKhongGioiHan()
    {
        var hanMuc = new AiDailyQuota(0);
        var nguoi = Guid.NewGuid();
        for (var i = 0; i < 1000; i++) Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
    }

    [Fact]
    public void GoiSongSong_KhongVuotTran()
    {
        // Hai request song song của cùng một người (câu trả lời + gợi ý câu hỏi tiếp) là chuyện
        // thường ngày; bộ đếm không khoá thì cả hai cùng đọc "còn 1 lượt" và cùng được qua.
        var hanMuc = new AiDailyQuota(100);
        var nguoi = Guid.NewGuid();
        var duocQua = 0;

        Parallel.For(0, 500, _ =>
        {
            if (hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed) Interlocked.Increment(ref duocQua);
        });

        Assert.Equal(100, duocQua);
    }

    [Fact]
    public void ThongBaoHetHanMuc_NoiRoSoLuotVaLucLamMoi()
    {
        var tb = AiQuotaRules.ExceededMessage(200);
        Assert.Contains("200", tb);
        Assert.Contains("0 giờ", tb);
    }

    // ── 🆕 (2026-10-29, đợt 33) Trần chung cả hệ thống ─────────────────────────────────────────

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData("-5", 0)]      // khác hạn mức riêng: hỏng ⇒ TẮT trần chung, giữ hành vi cũ trên máy cá nhân
    [InlineData("0", 0)]
    [InlineData("1500", 1500)]
    public void TranChung_DocCauHinh(string? cauHinh, int mongDoi)
        => Assert.Equal(mongDoi, AiQuotaRules.ResolveGlobalLimit(cauHinh));

    [Fact]
    public void TranChung_ChanNguoiThuHai_DuHoConLuotRieng()
    {
        var hanMuc = new AiDailyQuota(limit: 10, globalLimit: 3);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(a, TruocNuaDemVn).Allowed);
        Assert.True(hanMuc.TryConsume(a, TruocNuaDemVn).Allowed);
        Assert.True(hanMuc.TryConsume(b, TruocNuaDemVn).Allowed);

        var bThu2 = hanMuc.TryConsume(b, TruocNuaDemVn);
        Assert.False(bThu2.Allowed);
        Assert.True(bThu2.GlobalCap);
        // Bị trần chung chặn thì KHÔNG trừ lượt riêng của người đó.
        Assert.Equal(1, hanMuc.UsedToday(b, TruocNuaDemVn));
    }

    [Fact]
    public void TranChung_LamMoiLucNuaDemGioVietNam()
    {
        var hanMuc = new AiDailyQuota(limit: 10, globalLimit: 1);
        var nguoi = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        Assert.False(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        Assert.True(hanMuc.TryConsume(nguoi, SauNuaDemVn).Allowed);
    }

    [Fact]
    public void HetLuotRieng_BaoLaHanMucRieng_KhongPhaiTranChung()
    {
        var hanMuc = new AiDailyQuota(limit: 1, globalLimit: 100);
        var nguoi = Guid.NewGuid();

        Assert.True(hanMuc.TryConsume(nguoi, TruocNuaDemVn).Allowed);
        var lan2 = hanMuc.TryConsume(nguoi, TruocNuaDemVn);
        Assert.False(lan2.Allowed);
        Assert.False(lan2.GlobalCap);
    }

    [Fact]
    public void TranChung_GoiSongSong_KhongVuotTran()
    {
        var hanMuc = new AiDailyQuota(limit: 0, globalLimit: 50);
        var duocQua = 0;

        Parallel.For(0, 400, _ =>
        {
            if (hanMuc.TryConsume(Guid.NewGuid(), TruocNuaDemVn).Allowed) Interlocked.Increment(ref duocQua);
        });

        Assert.Equal(50, duocQua);
    }
}
