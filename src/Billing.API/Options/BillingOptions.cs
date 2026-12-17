namespace Billing.API.Options;

/// <summary>
/// Cấu hình bảng giá điện sạc và chính sách Ví điện tử được nạp từ appsettings.json (No Hardcoding).
/// </summary>
public class BillingOptions
{
    public const string SectionName = "Billing";

    // Đơn giá theo phút sạc (VNĐ / phút)
    public decimal PricePerMinute { get; set; } = 5000m;

    // Đơn giá theo sản lượng điện năng (VNĐ / kWh)
    public decimal PricePerKWh { get; set; } = 3858m;

    // Mức phí tối thiểu cho mỗi phiên sạc hợp lệ (VNĐ)
    public decimal MinimumChargeAmount { get; set; } = 1000m;

    // Số dư khuyến mãi khởi nghiệp khi tự động tạo Ví cho tài xế mới (VNĐ)
    public decimal InitialPromoBalance { get; set; } = 500000m;
}
