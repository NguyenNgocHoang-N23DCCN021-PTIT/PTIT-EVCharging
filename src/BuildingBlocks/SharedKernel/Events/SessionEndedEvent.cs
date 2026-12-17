using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện liên dịch vụ phát ra khi phiên sạc kết thúc tại SessionManagement.API.
/// Luồng SOA bất đồng bộ:
/// - Billing.API lắng nghe để lập hóa đơn và trừ tiền Ví điện tử.
/// - DeviceManagement.API lắng nghe để giải phóng trạng thái trụ sạc về "Available".
/// - SmartCharging.API lắng nghe để thu hồi công suất điện và phân bổ lại cho các trụ còn lại.
/// </summary>
public record SessionEndedEvent : IntegrationEvent
{
    // Mã định danh trụ sạc vừa kết thúc phiên sạc
    public string ChargerId { get; init; } = string.Empty;

    // Mã định danh tài xế sở hữu phiên sạc (để Billing trừ đúng Ví của người dùng)
    public string UserId { get; init; } = string.Empty;

    // Thời lượng sạc tính bằng phút
    public double DurationMinutes { get; init; }

    // Lượng điện năng tiêu thụ ước tính (kWh) trong suốt phiên sạc
    public double EnergyKWh { get; init; }

    // Constructor mặc định cho MassTransit Deserializer
    public SessionEndedEvent() : base() { }

    // Constructor nghiệp vụ (có giá trị mặc định cho userId và energyKWh để tương thích ngược)
    public SessionEndedEvent(string chargerId, double durationMinutes, string? userId = null, double energyKWh = 0) : base()
    {
        ChargerId = chargerId;
        DurationMinutes = durationMinutes;
        // Nếu không truyền UserId (trường hợp gọi nội bộ không định danh), tạm dùng ChargerId làm khóa ví
        UserId = string.IsNullOrWhiteSpace(userId) ? chargerId : userId;
        EnergyKWh = energyKWh;
    }
}
