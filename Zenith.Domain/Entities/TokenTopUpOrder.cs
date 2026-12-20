using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) ĐƠN NẠP TOKEN — qua VNPay, qua thanh toán mô phỏng, hoặc Admin tặng.
///
/// <see cref="Status"/> là token đồng thời: IPN của VNPay và trang quay về có thể tới CÙNG LÚC cho một đơn. Cả hai đọc
/// thấy "Chờ thanh toán" và cùng cộng token thì người dùng được cộng hai lần. Với token đồng thời, lần ghi thứ hai
/// không cập nhật được dòng nào (trạng thái đã đổi) ⇒ đọc lại ⇒ thấy "Đã thanh toán" ⇒ không cộng nữa.
/// </summary>
public class TokenTopUpOrder : BaseEntity
{
    public Guid UserId { get; set; }

    /// <summary>Mã đơn gửi sang VNPay (vnp_TxnRef): chỉ chữ số, duy nhất (chỉ mục duy nhất trong CSDL).</summary>
    public string TxnRef { get; set; } = string.Empty;

    public string PackageCode { get; set; } = string.Empty;
    public long AmountVnd { get; set; }
    public long Tokens { get; set; }

    /// <summary>"VNPay" | "Simulated" | "Admin".</summary>
    public string Provider { get; set; } = string.Empty;

    public TopUpStatus Status { get; set; } = TopUpStatus.Pending;
    public DateTime? PaidAtUtc { get; set; }

    /// <summary>Mã giao dịch phía VNPay, mã ngân hàng, mã phản hồi — để đối soát khi có khiếu nại.</summary>
    public string? ProviderTransactionNo { get; set; }
    public string? BankCode { get; set; }
    public string? ResponseCode { get; set; }

    /// <summary>Ghi chú (Admin tặng token vì sao).</summary>
    public string? Note { get; set; }
    public Guid? CreatedByAdminId { get; set; }
}
