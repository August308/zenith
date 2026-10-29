using Xunit;
using Zenith.Application.Features.Dashboard;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-07, đợt 7) Test cho bản đồ nhiệt và chuỗi ngày học.
///
/// ⚠️ Kỳ vọng đã đối chiếu bằng bản mô phỏng Python (sim_streak.py) trước khi viết. Phần dễ
/// sai nhất KHÔNG phải phép đếm chuỗi mà là hình dạng LƯỚI: nó phụ thuộc hôm nay là thứ mấy,
/// nên số ô đổi theo ngày chạy test — đúng loại test "hôm nay xanh, thứ Ba tuần sau đỏ" nếu
/// viết cẩu thả. Ở đây "hôm nay" luôn được truyền vào tường minh.
/// </summary>
public class StudyStreakTests
{
    /// <summary>2026-09-07 là một ngày THỨ HAI — chọn cố định để lưới có hình dạng biết trước.</summary>
    private static readonly DateTime ThuHai = new(2026, 9, 7);

    private static StudyStreak.DailyCount D(DateTime d, int n = 1) => new(d, n);

    /// <summary>Danh sách ngày liên tiếp kết thúc tại <paramref name="ketThuc"/>.</summary>
    private static List<StudyStreak.DailyCount> LienTiep(DateTime ketThuc, int soNgay, int moiNgay = 1)
        => Enumerable.Range(0, soNgay)
            .Select(i => D(ketThuc.AddDays(-i), moiNgay))
            .ToList();

    // ══ ① MỨC ĐẬM ═════════════════════════════════════════════════════════════

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 3)]
    [InlineData(10, 3)]
    [InlineData(11, 4)]
    [InlineData(500, 4)]
    public void MucDam_TheoNguongCoDinh(int soLuot, int mucMongDoi)
        => Assert.Equal(mucMongDoi, StudyStreak.LevelOf(soLuot));

    [Fact]
    public void MucDam_KhongPhuThuocDuLieuCuaNguoiKHAC()
    {
        // Đây là toàn bộ lý do chọn ngưỡng CỐ ĐỊNH thay vì tứ phân vị: một ô 1 lượt phải luôn
        // là mức 1, dù người đó có ngày 500 lượt hay không. Thang tự co giãn sẽ làm người mới
        // dùng thấy ô đậm nhất ngay ngày đầu tiên.
        var itOi   = StudyStreak.Build(new[] { D(ThuHai, 1) }, ThuHai);
        var nhieu  = StudyStreak.Build(new[] { D(ThuHai, 1), D(ThuHai.AddDays(-1), 500) }, ThuHai);

        Assert.Equal(1, itOi.Cells.Single(c => c.Date == ThuHai).Level);
        Assert.Equal(1, nhieu.Cells.Single(c => c.Date == ThuHai).Level);
    }

    [Fact]
    public void SoLuotAM_HoacBANG_KHONG_KhongTinhLaNgayCoHoc()
    {
        var snap = StudyStreak.Build(new[] { D(ThuHai, 0), D(ThuHai.AddDays(-1), -3) }, ThuHai);
        Assert.Equal(0, snap.ActiveDays);
        Assert.Equal(0, snap.CurrentStreak);
    }

    // ══ ② LƯỚI ════════════════════════════════════════════════════════════════

    [Fact]
    public void Luoi_LuonBatDauBangMotNgayTHU_HAI()
    {
        // Lịch Việt Nam bắt đầu tuần bằng thứ Hai, và người dùng đối chiếu bản đồ này với
        // lịch trong đầu họ. Lệch một ngày là mọi phép "tuần trước tôi học hôm nào" đều sai.
        //
        // ⚠️ DayOfWeek của .NET đánh Chủ nhật = 0, nên phép lùi về đầu tuần rất dễ viết sai
        // một ngày. Kiểm với BẢY ngày "hôm nay" khác nhau để không có thứ nào lọt lưới.
        for (var i = 0; i < 7; i++)
        {
            var homNay = ThuHai.AddDays(i);
            var snap = StudyStreak.Build(Array.Empty<StudyStreak.DailyCount>(), homNay);

            Assert.Equal(DayOfWeek.Monday, snap.Cells[0].Date.DayOfWeek);
            Assert.Equal(homNay, snap.Cells[^1].Date);
        }
    }

    [Fact]
    public void Luoi_LienTuc_KhongThieuNgayNao()
    {
        var snap = StudyStreak.Build(Array.Empty<StudyStreak.DailyCount>(), ThuHai);

        for (var i = 1; i < snap.Cells.Count; i++)
            Assert.Equal(1, (snap.Cells[i].Date - snap.Cells[i - 1].Date).TotalDays);
    }

    [Fact]
    public void Luoi_PhuDU_SoTuanYeuCau()
    {
        // Hôm nay là thứ Hai ⇒ lưới gồm 17 tuần trọn vẹn cộng đúng một ngày = 120 ô.
        // Con số này lấy từ sim_streak.py, không phải nhẩm.
        var snap = StudyStreak.Build(Array.Empty<StudyStreak.DailyCount>(), ThuHai);
        Assert.Equal(120, snap.Cells.Count);
        Assert.Equal(StudyStreak.Weeks, snap.Columns);

        // Chủ nhật là ngày cuối tuần ⇒ lưới đầy đủ 18 × 7 = 126 ô.
        var chuNhat = StudyStreak.Build(Array.Empty<StudyStreak.DailyCount>(), ThuHai.AddDays(6));
        Assert.Equal(126, chuNhat.Cells.Count);
        Assert.Equal(StudyStreak.Weeks, chuNhat.Columns);
    }

    [Fact]
    public void HoatDongNGOAI_KhoangHienThi_KhongVaoLuoi_NhungVanTinhKyLuc()
    {
        // Kỷ lục cố ý tính trên TOÀN BỘ dữ liệu, không cắt theo cửa sổ 18 tuần: cắt thì con
        // số tự giảm dần theo thời gian mà người dùng không hiểu vì sao mình "mất" kỷ lục.
        var xaXua = LienTiep(ThuHai.AddDays(-300), 20);
        var snap = StudyStreak.Build(xaXua, ThuHai);

        Assert.Equal(0, snap.ActiveDays);       // không ô nào trong lưới có dữ liệu
        Assert.Equal(0, snap.TotalActions);
        Assert.Equal(20, snap.LongestStreak);   // nhưng kỷ lục vẫn được ghi nhận
    }

    // ══ ③ CHUỖI NGÀY ══════════════════════════════════════════════════════════

    [Fact]
    public void KhongCoDuLieu_MoiConSoBangKhong()
    {
        var snap = StudyStreak.Build(Array.Empty<StudyStreak.DailyCount>(), ThuHai);
        Assert.Equal(0, snap.CurrentStreak);
        Assert.Equal(0, snap.LongestStreak);
        Assert.False(snap.AtRisk);
        Assert.Contains("buổi đầu tiên", snap.Message);
    }

    [Fact]
    public void DuLieuNull_KhongNem()
        => Assert.Equal(0, StudyStreak.Build(null, ThuHai).CurrentStreak);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(10, 10)]
    public void ChuoiTinhToiHOM_NAY(int soNgay, int mongDoi)
    {
        var snap = StudyStreak.Build(LienTiep(ThuHai, soNgay), ThuHai);
        Assert.Equal(mongDoi, snap.CurrentStreak);
        Assert.False(snap.AtRisk);
    }

    [Fact]
    public void HOM_NAY_CHUA_HOC_ThiChuoiVanSong_NhungGanCoTREO()
    {
        // ⚠️ QUYẾT ĐỊNH THIẾT KẾ TRUNG TÂM. Nếu bắt chuỗi phải kết thúc ở hôm nay thì mỗi
        // sáng thức dậy mọi người đều thấy chuỗi về 0 — vừa sai (ngày chưa hết) vừa phản tác
        // dụng. Test này khoá hành vi đó lại.
        var snap = StudyStreak.Build(LienTiep(ThuHai.AddDays(-1), 5), ThuHai);

        Assert.Equal(5, snap.CurrentStreak);
        Assert.True(snap.AtRisk);
        Assert.Contains("đang treo", snap.Message);
    }

    [Fact]
    public void DUT_HAI_NGAY_ThiChuoiVeKhong_VaKHONG_ConTreo()
    {
        // Bỏ hai ngày là đứt thật. AtRisk phải là FALSE — "treo" chỉ có nghĩa khi còn cứu
        // được bằng cách học hôm nay; ở đây không còn gì để cứu.
        var snap = StudyStreak.Build(LienTiep(ThuHai.AddDays(-2), 5), ThuHai);

        Assert.Equal(0, snap.CurrentStreak);
        Assert.False(snap.AtRisk);
        Assert.Contains("đã đứt", snap.Message);
    }

    [Fact]
    public void KyLuc_LayChuoiDAI_NHAT_KhongPhaiChuoiHienTai()
    {
        var duLieu = new List<StudyStreak.DailyCount>();
        duLieu.AddRange(LienTiep(ThuHai.AddDays(-40), 15));   // kỷ lục cũ
        duLieu.Add(D(ThuHai));                                 // chuỗi hiện tại 1 ngày

        var snap = StudyStreak.Build(duLieu, ThuHai);
        Assert.Equal(1, snap.CurrentStreak);
        Assert.Equal(15, snap.LongestStreak);
        Assert.Contains("Kỷ lục của bạn là 15", snap.Message);
    }

    [Fact]
    public void NgayDauTIEN_ThatSu_ThiMoiNoiLaNgayDauTien()
    {
        // ⚠️ Cặp đôi với test ngay dưới, và cùng khoá một lỗi THẬT của bản đầu: nhánh "1"
        // trong biểu thức switch đứng TRƯỚC nhánh kỷ lục, nên người quay lại sau khi từng có
        // chuỗi 15 ngày cũng bị chào bằng "Ngày đầu tiên" và kỷ lục biến mất khỏi màn hình —
        // đúng khoảnh khắc con số đó có sức thúc đẩy lớn nhất.
        var snap = StudyStreak.Build(new[] { D(ThuHai) }, ThuHai);

        Assert.Equal(1, snap.CurrentStreak);
        Assert.Equal(1, snap.LongestStreak);
        Assert.Contains("Ngày đầu tiên", snap.Message);
    }

    [Fact]
    public void QuayLaiSauKhiTungCoKyLuc_ThiNHAC_LaiKyLucChuKhongPhaiNgayDauTien()
    {
        var duLieu = new List<StudyStreak.DailyCount>();
        duLieu.AddRange(LienTiep(ThuHai.AddDays(-40), 15));
        duLieu.Add(D(ThuHai));

        var snap = StudyStreak.Build(duLieu, ThuHai);

        Assert.Equal(1, snap.CurrentStreak);
        Assert.DoesNotContain("Ngày đầu tiên", snap.Message);
        Assert.Contains("15", snap.Message);
    }

    // ══ ⑤ LỌC HÀNH ĐỘNG ═══════════════════════════════════════════════════════

    [Fact]
    public void DanhSachHanhDongHoc_KHONG_ChuaDangNhapVaSuaHoSo()
    {
        // Nếu "Login" lọt vào danh sách thì MỞ ỨNG DỤNG RA LÀ ĐỦ GIỮ CHUỖI — con số không
        // còn đo thói quen học, và vì không thể mất được nên cũng không tạo động lực nào.
        Assert.DoesNotContain("Login", StudyStreak.StudyActionPrefixes);
        Assert.DoesNotContain("Register", StudyStreak.StudyActionPrefixes);
        Assert.DoesNotContain("UpdateProfile", StudyStreak.StudyActionPrefixes);
    }

    [Theory]
    [InlineData("ReviewFlashcard")]
    [InlineData("SubmitQuiz")]
    [InlineData("RagChat")]
    [InlineData("MockExam")]
    public void DanhSachHanhDongHoc_CO_DuCacHanhViHocCotLoi(string tienTo)
        => Assert.Contains(tienTo, StudyStreak.StudyActionPrefixes);

    [Fact]
    public void ChuoiHienTaiBangKyLuc_ThiNoiLaDaiNhatTuTruocToiNay()
    {
        var snap = StudyStreak.Build(LienTiep(ThuHai, 7), ThuHai);
        Assert.Equal(snap.CurrentStreak, snap.LongestStreak);
        Assert.Contains("dài nhất từ trước tới nay", snap.Message);
    }

    // ══ ④ CHUẨN HOÁ ĐẦU VÀO ═══════════════════════════════════════════════════

    [Fact]
    public void NgayTRUNG_NHAU_DuocCONG_DON_ChuKhongGhiDe()
    {
        // Tầng đọc dữ liệu có thể gom từ nhiều nguồn; ghi đè sẽ làm mất lượt một cách âm thầm.
        var snap = StudyStreak.Build(new[] { D(ThuHai, 4), D(ThuHai, 3) }, ThuHai);

        Assert.Equal(7, snap.TotalActions);
        Assert.Equal(3, snap.Cells.Single(c => c.Date == ThuHai).Level);   // 7 lượt ⇒ mức 3
    }

    [Fact]
    public void PhanGIO_TrongDuLieuVaoBiBoQua()
    {
        // Dấu thời gian đi vào có thể còn phần giờ (tuỳ cách tầng dữ liệu gom). Hai lượt cùng
        // một ngày nhưng khác giờ phải rơi vào CÙNG một ô, nếu không thì chuỗi ngày đếm sai.
        var snap = StudyStreak.Build(new[]
        {
            new StudyStreak.DailyCount(ThuHai.AddHours(6), 1),
            new StudyStreak.DailyCount(ThuHai.AddHours(23), 2)
        }, ThuHai.AddHours(15));

        Assert.Equal(3, snap.TotalActions);
        Assert.Equal(1, snap.ActiveDays);
        Assert.Equal(1, snap.CurrentStreak);
    }

    [Fact]
    public void TongSoLuot_KhopVoiTongCacO()
    {
        // 🔧 (2026-09-07, vòng rà đợt 7) Khẳng định bằng SỐ ĐẾM ĐỘC LẬP, không phải bằng
        // chính biểu thức của bản hiện thực.
        //
        // Bản trước viết Assert.Equal(snap.Cells.Sum(c => c.Count), snap.TotalActions): cả
        // hai vế đều rút từ cùng một đối tượng kết quả, nên nếu Build đếm sai cả hai chỗ theo
        // cùng một kiểu — đúng loại lỗi hay gặp nhất, vì chúng chạy trên cùng bộ dữ liệu đã
        // lọc — test vẫn xanh. Một test không thể đỏ thì không bảo vệ được gì.
        //
        // Nay số kỳ vọng tính từ ĐẦU VÀO: 30 ngày × 3 lượt.
        var duLieu = LienTiep(ThuHai, 30, moiNgay: 3);
        var snap = StudyStreak.Build(duLieu, ThuHai);

        Assert.Equal(90, snap.TotalActions);
        Assert.Equal(30, snap.ActiveDays);
        Assert.Equal(90, snap.Cells.Sum(c => c.Count));
        Assert.Equal(30, snap.Cells.Count(c => c.Count > 0));
    }
}
