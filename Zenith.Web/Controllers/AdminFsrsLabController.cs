using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Flashcards;
using Zenith.Application.Features.Flashcards.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-12-11, đợt 53) Trang Quản trị → CÁ NHÂN HOÁ FSRS.
///
/// Hai phần, cố ý tách bạch:
///   1. DỮ LIỆU THẬT: bao nhiêu người đang dùng lịch ôn riêng, bao nhiêu người đủ lần ôn để được thử, người ôn nhiều nhất
///      có bao nhiêu lần. Đọc thẳng từ CSDL, không làm đẹp — ngày mở trang này lần đầu, cả ba con số gần như bằng 0.
///   2. PHÒNG THỬ NGHIỆM (MÔ PHỎNG): chạy đúng bộ huấn luyện thật (FsrsOptimizer) trên người học giả có mô hình trí nhớ đã
///      biết (FsrsLab) — thấy nó học được gì, khi nào nó từ chối, và so với đáp án. Không ghi gì vào CSDL.
/// Kế thừa AdminControllerBase ⇒ người không phải Admin nhận 404.
/// </summary>
[Route("admin/fsrs-lab")]
public class AdminFsrsLabController : AdminControllerBase
{
    public AdminFsrsLabController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    public sealed record RealData(int Personalized, int Eligible, int MaxReviews, int Threshold);

    public sealed record PageModel(
        RealData Real, FsrsLab.LabResult? Lab,
        FsrsLab.LearnerProfile Profile, int Cards, int ReviewsPerCard, int SeedIndex);

    /// <param name="hoSo">Hồ sơ người học mô phỏng (0 quên nhanh, 1 trung bình, 2 nhớ lâu). Trống ⇒ chưa chạy thí nghiệm.</param>
    /// <param name="the">Số thẻ mô phỏng.</param>
    /// <param name="lan">Số lần ôn mỗi thẻ.</param>
    /// <param name="lanMp">Chỉ số lần mô phỏng (hạt giống cố định, 0–4).</param>
    [HttpGet("")]
    public async Task<IActionResult> Index(int? hoSo = null, int the = FsrsLab.DefaultCards,
        int lan = FsrsLab.DefaultReviewsPerCard, int lanMp = FsrsLab.DefaultSeedIndex, CancellationToken ct = default)
    {
        var real = new RealData(
            await Uow.Users.CountFsrsPersonalizedAsync(ct),
            (await Uow.ActivityLogs.GetUserIdsWithEnoughReviewsAsync(
                FsrsPersonalization.ReviewActionPrefix, GetFsrsStatusQueryHandler.Threshold, ct)).Count,
            await Uow.ActivityLogs.GetMaxPerUserCountByActionPrefixAsync(FsrsPersonalization.ReviewActionPrefix, ct),
            GetFsrsStatusQueryHandler.Threshold);

        // Chặn đầu vào ở ĐÂY lẫn trong FsrsLab.Run: trang hiện lại đúng giá trị đã dùng, không hiện số người dùng gõ.
        var soThe = Math.Clamp(the, FsrsLab.MinCards, FsrsLab.MaxCards);
        var soLan = Math.Clamp(lan, FsrsLab.MinReviewsPerCard, FsrsLab.MaxReviewsPerCard);
        var lanMoPhong = Math.Clamp(lanMp, 0, FsrsLab.Seeds.Length - 1);
        var hoSoChon = hoSo is int h && Enum.IsDefined(typeof(FsrsLab.LearnerProfile), h)
            ? (FsrsLab.LearnerProfile)h : (FsrsLab.LearnerProfile?)null;

        // Tính toán thuần CPU, 0,3–2 giây trên máy chủ nhỏ ở lần đầu; kết quả được FsrsLab nhớ lại theo tham số.
        var lab = hoSoChon is { } p ? FsrsLab.Run(p, soThe, soLan, lanMoPhong) : null;

        return View("~/Views/AdminFsrsLab/Index.cshtml",
            new PageModel(real, lab, hoSoChon ?? FsrsLab.LearnerProfile.QuenNhanh, soThe, soLan, lanMoPhong));
    }
}
