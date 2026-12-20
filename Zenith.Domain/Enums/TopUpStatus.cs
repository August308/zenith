namespace Zenith.Domain.Enums;

/// <summary>🆕 (2026-12-17, đợt 55) Trạng thái đơn nạp token. Lưu dạng số — KHÔNG đổi giá trị của mục đã có.</summary>
public enum TopUpStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    Cancelled = 3
}
