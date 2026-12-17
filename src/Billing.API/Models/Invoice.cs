using SharedKernel;

namespace Billing.API.Models;

/// <summary>
/// Thực thể Hóa đơn phiên sạc (Aggregate Root theo chuẩn DDD).
/// Lưu trữ đầy đủ thông tin định danh tài xế, trụ sạc, thời lượng, điện năng và trạng thái thanh toán.
/// </summary>
public class Invoice : Entity<Guid>, IAggregateRoot
{
    public string ChargerId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public double DurationMinutes { get; private set; }
    public double EnergyKWh { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Status { get; private set; } = "Pending";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    // Constructor trống bắt buộc để EF Core nạp dữ liệu từ PostgreSQL
    protected Invoice() { }

    /// <summary>
    /// Khởi tạo hóa đơn mới và tự động tính tổng tiền (dùng kiểu decimal tránh sai số dấu phẩy động).
    /// </summary>
    public Invoice(
        string chargerId,
        double durationMinutes,
        decimal pricePerMinute,
        string? userId = null,
        double energyKWh = 0,
        decimal minimumChargeAmount = 0)
    {
        Id = Guid.NewGuid();
        ChargerId = chargerId;
        UserId = string.IsNullOrWhiteSpace(userId) ? chargerId : userId;
        DurationMinutes = Math.Max(0, durationMinutes);
        EnergyKWh = Math.Max(0, energyKWh);

        var rawAmount = Math.Round((decimal)DurationMinutes * pricePerMinute, 0);
        TotalAmount = rawAmount < minimumChargeAmount ? minimumChargeAmount : rawAmount;
        Status = "Pending";
        CreatedAt = DateTime.UtcNow;
    }

    public void MarkAsPaid() => Status = "Paid";
    public void MarkAsUnpaid() => Status = "Unpaid";
}
