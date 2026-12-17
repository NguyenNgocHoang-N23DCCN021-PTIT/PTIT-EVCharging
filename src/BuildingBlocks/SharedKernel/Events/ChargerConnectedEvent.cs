using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện phát ra từ Ocpp.Gateway khi một trụ sạc vật lý kết nối (BootNotification) vào hệ thống.
/// DeviceManagement.API sẽ lắng nghe sự kiện này để đăng ký hoặc cập nhật trạng thái trụ sạc sang "Connected".
/// </summary>
public record ChargerConnectedEvent : IntegrationEvent
{
    // Mã định danh duy nhất của trụ sạc
    public Guid ChargerId { get; init; }

    // Tên hiển thị hoặc mã hiệu phần cứng của trụ sạc
    public string ChargerName { get; init; } = string.Empty;

    // Constructor mặc định hỗ trợ giải tuần tự JSON/MassTransit
    public ChargerConnectedEvent() : base() { }

    // Constructor khởi tạo sự kiện kết nối
    public ChargerConnectedEvent(Guid chargerId, string chargerName) : base()
    {
        ChargerId = chargerId;
        ChargerName = chargerName;
    }
}
