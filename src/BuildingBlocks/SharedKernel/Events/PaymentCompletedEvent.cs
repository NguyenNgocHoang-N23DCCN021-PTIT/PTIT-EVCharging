using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Bản ghi sự kiện Thanh toán hoàn tất (Immutable Record).
/// Luồng SOA: Billing.API -> RabbitMQ -> Notification.API (bắn Push Notification xác nhận hóa đơn).
/// </summary>
public record PaymentCompletedEvent : IntegrationEvent
{
    // Mã trụ sạc đã thực hiện phiên sạc
    public string ChargerId { get; init; } = string.Empty;

    // Mã định danh tài xế bị trừ tiền ví
    public string UserId { get; init; } = string.Empty;

    // Số tiền đã trừ thành công (VNĐ)
    public decimal AmountDeducted { get; init; }

    // Số dư còn lại trong ví sau khi thanh toán
    public decimal RemainingBalance { get; init; }

    // Constructor mặc định cho MassTransit Deserializer
    public PaymentCompletedEvent() : base() { }

    public PaymentCompletedEvent(string chargerId, decimal amountDeducted, string? userId = null, decimal remainingBalance = 0) : base()
    {
        ChargerId = chargerId;
        UserId = string.IsNullOrWhiteSpace(userId) ? chargerId : userId;
        AmountDeducted = amountDeducted;
        RemainingBalance = remainingBalance;
    }
}
