using Xunit;
using Zenith.Application.Common;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc theo request (RequestReadCache).
///
/// Điều quan trọng nhất cần giữ: đọc lại SAU KHI GHI phải ra dữ liệu mới. UnitOfWork gọi Invalidate với các kiểu
/// thực thể sắp đổi ngay trước mỗi SaveChanges; các ca dưới đây khoá đúng hành vi đó ở mức lớp thuần.
/// </summary>
public class RequestReadCacheTests
{
    private sealed class A { }
    private sealed class B { }

    [Fact]
    public async Task Lan_thu_hai_cung_khoa_khong_nap_lai()
    {
        var c = new RequestReadCache();
        var soLanNap = 0;
        Task<int> Nap() { soLanNap++; return Task.FromResult(42); }

        Assert.Equal(42, await c.GetOrLoadAsync("k", new[] { typeof(A) }, Nap));
        Assert.Equal(42, await c.GetOrLoadAsync("k", new[] { typeof(A) }, Nap));
        Assert.Equal(1, soLanNap);
    }

    [Fact]
    public async Task Khoa_khac_nhau_nap_rieng()
    {
        var c = new RequestReadCache();
        Assert.Equal(1, await c.GetOrLoadAsync("k1", new[] { typeof(A) }, () => Task.FromResult(1)));
        Assert.Equal(2, await c.GetOrLoadAsync("k2", new[] { typeof(A) }, () => Task.FromResult(2)));
        Assert.Equal(2, c.Count);
    }

    [Fact]
    public async Task Ghi_vao_kieu_phu_thuoc_thi_mat_muc()
    {
        var c = new RequestReadCache();
        await c.GetOrLoadAsync("k", new[] { typeof(A) }, () => Task.FromResult("cu"));
        c.Invalidate(new HashSet<Type> { typeof(A) });
        Assert.Equal("moi", await c.GetOrLoadAsync("k", new[] { typeof(A) }, () => Task.FromResult("moi")));
    }

    [Fact]
    public async Task Ghi_vao_kieu_khong_lien_quan_thi_giu_muc()
    {
        // Lưu ảnh điểm yếu (kiểu B) không được xoá bản nhớ lượt làm bài (kiểu A) — đó là lý do có danh sách phụ thuộc.
        var c = new RequestReadCache();
        await c.GetOrLoadAsync("k", new[] { typeof(A) }, () => Task.FromResult("cu"));
        c.Invalidate(new HashSet<Type> { typeof(B) });
        Assert.Equal("cu", await c.GetOrLoadAsync("k", new[] { typeof(A) }, () => Task.FromResult("moi")));
    }

    [Fact]
    public async Task Muc_phu_thuoc_nhieu_kieu_mat_khi_mot_kieu_doi()
    {
        var c = new RequestReadCache();
        await c.GetOrLoadAsync("luot", new[] { typeof(A), typeof(B) }, () => Task.FromResult(1));
        c.Invalidate(new HashSet<Type> { typeof(B) });
        Assert.Equal(0, c.Count);
    }

    [Fact]
    public async Task Set_dat_san_thi_lan_doc_sau_khong_nap()
    {
        var c = new RequestReadCache();
        c.Set(RequestReadCache.KhoaTheDenHan(Guid.Empty), new[] { typeof(A) }, 7);
        var daNap = false;
        var v = await c.GetOrLoadAsync(RequestReadCache.KhoaTheDenHan(Guid.Empty), new[] { typeof(A) },
            () => { daNap = true; return Task.FromResult(0); });
        Assert.Equal(7, v);
        Assert.False(daNap);
    }

    [Fact]
    public async Task Vuot_gioi_han_thi_xoa_sach_roi_dem_lai()
    {
        // Việc nền lặp qua mọi người dùng trên cùng một UnitOfWork — bộ nhớ đệm không được phình theo số người dùng.
        var c = new RequestReadCache();
        for (var i = 0; i < RequestReadCache.SoMucToiDa + 5; i++)
            await c.GetOrLoadAsync("k" + i, new[] { typeof(A) }, () => Task.FromResult(i));
        Assert.True(c.Count <= RequestReadCache.SoMucToiDa);
    }

    [Fact]
    public async Task Clear_xoa_het()
    {
        var c = new RequestReadCache();
        await c.GetOrLoadAsync("k", new[] { typeof(A) }, () => Task.FromResult(1));
        c.Clear();
        Assert.Equal(0, c.Count);
    }

    [Fact]
    public async Task Gia_tri_null_van_duoc_nho()
    {
        // Ví dụ "không có ảnh điểm yếu nào": null là một câu trả lời hợp lệ, không phải "chưa nạp".
        var c = new RequestReadCache();
        var soLanNap = 0;
        Task<string?> Nap() { soLanNap++; return Task.FromResult<string?>(null); }
        await c.GetOrLoadAsync("k", new[] { typeof(A) }, Nap);
        await c.GetOrLoadAsync("k", new[] { typeof(A) }, Nap);
        Assert.Equal(1, soLanNap);
    }
}
