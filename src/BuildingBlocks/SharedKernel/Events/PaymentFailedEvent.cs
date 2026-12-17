using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện phát ra khi Billing.API không thể trừ tiền trong Ví điện tử (ví dụ: số dư không đủ).
/// Giúp hệ thống xử lý lỗi bất đồng bộ một cách lịch sự (Graceful Failure) thay vì làm sập Consumer,
/// đồng thời kích hoạt Notification.API gửi cảnh báo nạp tiền cho tài xế.
/// </summary>
public record PaymentFailedEvent : IntegrationEvent
{
    // Mã trụ sạc phát sinh giao dịch
    public string ChargerId { get; init; } = string.Empty;

    // Mã người dùng chủ ví
    public string UserId { get; init; } = string.Empty;

    // Số tiền cần thanh toán
    public decimal AmountDue { get; init; }

    // Lý do thất bại (ví dụ: Số dư hiện tại không đủ)
    public string Reason { get; init; } = string.Empty;

    // Constructor mặc định cho MassTransit Deserializer
    public PaymentFailedEvent() : base() { }

    public PaymentFailedEvent(string chargerId, string userId, decimal amountDue, string reason) : base()
    {
        ChargerId = chargerId;
        UserId = userId;
        AmountDue = amountDue;
        Reason = reason;
    }
}
