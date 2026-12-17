using MassTransit;
using SharedKernel.Events;
using SmartCharging.API.Services;

namespace SmartCharging.API.Consumers;

/// <summary>
/// Lắng nghe sự kiện bắt đầu sạc để kích hoạt cân bằng tải và gửi lệnh giới hạn công suất mới xuống phần cứng.
/// </summary>
public class SessionStartedEventConsumer : IConsumer<SessionStartedEvent>
{
    private readonly LoadBalancingEngine _engine;
    private readonly ILogger<SessionStartedEventConsumer> _logger;

    public SessionStartedEventConsumer(LoadBalancingEngine engine, ILogger<SessionStartedEventConsumer> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<SessionStartedEvent> context)
    {
        var allocations = _engine.RegisterChargerAndRebalance(context.Message.ChargerId);

        foreach (var item in allocations)
        {
            await context.Publish(new PowerLimitAdjustedEvent(
                item.ChargerId,
                item.AllocatedPowerKw,
                item.ActiveChargersCount,
                item.StationGridLimitKw));
        }

        _logger.LogInformation(
            "[SMART CHARGING] Trụ {ChargerId} bắt đầu sạc -> Đã cân bằng tải cho {Count} trụ đang hoạt động.",
            context.Message.ChargerId, allocations.Count);
    }
}

/// <summary>
/// Lắng nghe sự kiện kết thúc sạc để thu hồi công suất và cấp thêm cho các trụ còn lại.
/// </summary>
public class SessionEndedEventConsumer : IConsumer<SessionEndedEvent>
{
    private readonly LoadBalancingEngine _engine;
    private readonly ILogger<SessionEndedEventConsumer> _logger;

    public SessionEndedEventConsumer(LoadBalancingEngine engine, ILogger<SessionEndedEventConsumer> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<SessionEndedEvent> context)
    {
        var allocations = _engine.UnregisterChargerAndRebalance(context.Message.ChargerId);

        foreach (var item in allocations)
        {
            await context.Publish(new PowerLimitAdjustedEvent(
                item.ChargerId,
                item.AllocatedPowerKw,
                item.ActiveChargersCount,
                item.StationGridLimitKw));
        }

        _logger.LogInformation(
            "[SMART CHARGING] Trụ {ChargerId} dừng sạc -> Giải phóng tải, còn {Count} trụ đang sạc.",
            context.Message.ChargerId, allocations.Count);
    }
}
