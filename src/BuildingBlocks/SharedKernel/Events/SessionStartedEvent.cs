using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện phát ra khi một phiên sạc chính thức bắt đầu tại SessionManagement.API.
/// Luồng SOA bất đồng bộ:
/// - DeviceManagement.API lắng nghe để đổi trạng thái trụ sạc sang "Charging".
/// - SmartCharging.API lắng nghe để tính toán lại phân bổ công suất lưới điện (Load Balancing).
/// - Notification.API lắng nghe để thông báo bắt đầu sạc cho tài xế.
/// </summary>
public record SessionStartedEvent : IntegrationEvent
{
    // Mã định danh trụ sạc đang được cắm súng sạc
    public string ChargerId { get; init; } = string.Empty;

    // Mã định danh người dùng (tài xế) thực hiện phiên sạc
    public string UserId { get; init; } = string.Empty;

    // Thời điểm bắt đầu sạc theo chuẩn giờ quốc tế UTC
    public DateTime StartedAtUtc { get; init; }

    // Constructor mặc định cho MassTransit Deserializer
    public SessionStartedEvent() : base() { }

    // Constructor khởi tạo sự kiện bắt đầu phiên sạc
    public SessionStartedEvent(string chargerId, string userId, DateTime startedAtUtc) : base()
    {
        ChargerId = chargerId;
        UserId = userId;
        StartedAtUtc = startedAtUtc;
    }
}
