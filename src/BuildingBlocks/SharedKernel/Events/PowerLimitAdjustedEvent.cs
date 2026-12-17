using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện phát ra từ SmartCharging.API khi thuật toán cân bằng tải điều chỉnh lại
/// công suất tối đa (kW) được phép cấp cho từng trụ sạc nhằm chống quá tải trạm biến áp.
/// Luồng SOA: SmartCharging.API -> RabbitMQ -> Ocpp.Gateway (gửi lệnh SetChargingProfile xuống phần cứng) & Notification.API.
/// </summary>
public record PowerLimitAdjustedEvent : IntegrationEvent
{
    // Mã định danh trụ sạc cần điều chỉnh công suất
    public string ChargerId { get; init; } = string.Empty;

    // Mức công suất giới hạn mới tính bằng kW
    public double AllocatedPowerKw { get; init; }

    // Tổng số trụ sạc đang hoạt động đồng thời tại trạm
    public int ActiveChargersCount { get; init; }

    // Tổng công suất giới hạn của toàn trạm (kW)
    public double StationGridLimitKw { get; init; }

    // Constructor mặc định cho MassTransit Deserializer
    public PowerLimitAdjustedEvent() : base() { }

    public PowerLimitAdjustedEvent(string chargerId, double allocatedPowerKw, int activeChargersCount, double stationGridLimitKw) : base()
    {
        ChargerId = chargerId;
        AllocatedPowerKw = allocatedPowerKw;
        ActiveChargersCount = activeChargersCount;
        StationGridLimitKw = stationGridLimitKw;
    }
}
