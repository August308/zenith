using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Demo;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) CHẾ ĐỘ TRÌNH DIỄN — gieo (và dọn) dữ liệu mẫu cho chính tài khoản
/// đang đăng nhập.
///
/// ━━ VÌ SAO LÀ MỘT TRANG, KHÔNG PHẢI MỘT SCRIPT SQL ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Script SQL phải mở SSMS, phải sửa userId bằng tay, và sai một chữ là hỏng cơ sở dữ liệu
/// ngay trước buổi bảo vệ. Một nút bấm thì luôn gieo đúng cho người đang đăng nhập, và có nút
/// dọn đi kèm — thứ mà script hầu như không bao giờ có.
///
/// ━━ AI ĐƯỢC DÙNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Admin luôn được. Người dùng thường CHỈ khi cấu hình bật "Demo:Enabled". Mặc định TẮT: trên
/// một hệ thống thật, dữ liệu giả trong bảng xếp hạng và trong thống kê của giảng viên là thứ
/// không ai muốn, và nó lẫn vào rất nhanh.
/// </summary>
public class DemoController : ZenithControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public DemoController(ICurrentUserService currentUser, IUnitOfWork uow, AppDbContext db, IConfiguration config)
        : base(currentUser, uow)
    {
        _db = db;
        _config = config;
    }

    /// <summary>Bật cho người dùng thường hay không. Admin bỏ qua cờ này.</summary>
    private bool DuocPhep => IsAdmin || _config.GetValue<bool>("Demo:Enabled");

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        // 404 chứ không phải 403, cùng quy ước với AdminControllerBase: không xác nhận cho người
        // lạ biết là có một trang gieo dữ liệu tồn tại.
        if (!DuocPhep) return NotFound();

        // Đã có dữ liệu demo chưa — quyết định trang hiện nút "Gieo" hay cả nút "Dọn".
        ViewBag.HasDemo = await _db.Documents.AnyAsync(d => d.UserId == userId && d.Title.Contains(DemoPlan.Marker), ct);
        ViewBag.Days = DemoPlan.Days;
        ViewBag.Topics = DemoPlan.Topics.Select(t => t.Name).ToList();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Seed([FromServices] Zenith.Application.Common.FeatureFlags tinhNang, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        if (!DuocPhep) return NotFound();

        var kq = await DemoSeeder.SeedAsync(_db, userId, DateTime.UtcNow, ct);

        // ClearTracking sau khi gieo: các repository dùng CHUNG DbContext này, và những thực thể
        // vừa thêm còn nằm trong bộ theo dõi thay đổi. Không dọn thì trang kế tiếp có thể đọc
        // phải bản trong bộ nhớ thay vì truy vấn lại — sai lệch rất khó lần ra.
        Uow.ClearTracking();

        // 🔧 (2026-12-13, đợt 54.1) Vế "+N XP" chỉ nói khi nhóm game bật — tắt thì XP không hiện ở đâu, câu này thành số lạ.
        TempData["Success"] = $"Đã tạo dữ liệu trình diễn: {kq.Attempts} lượt làm bài, {kq.Flashcards} thẻ ghi nhớ, "
                            + $"{kq.Logs} hoạt động trong {DemoPlan.Days} ngày" + (tinhNang.Gamification ? $", +{kq.Xp} XP." : ".");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        if (!DuocPhep) return NotFound();

        var soDong = await DemoSeeder.ClearAsync(_db, userId, ct);
        Uow.ClearTracking();

        TempData["Success"] = $"Đã xoá {soDong} dòng dữ liệu trình diễn. Dữ liệu học thật của bạn không bị đụng tới.";
        return RedirectToAction("Index");
    }
}
