using MassTransit;
using Ocpp.Gateway.Services;
using SharedKernel.Events;

namespace Ocpp.Gateway.Consumers;

/// <summary>
/// Lắng nghe lệnh điều chỉnh giới hạn công suất từ SmartCharging.API
/// và truyền khung tin OCPP SetChargingProfile xuống trụ sạc phần cứng qua WebSocket.
/// </summary>
public class PowerLimitAdjustedEventConsumer : IConsumer<PowerLimitAdjustedEvent>
{
    private readonly OcppConnectionManager _connectionManager;
    private readonly ILogger<PowerLimitAdjustedEventConsumer> _logger;

    public PowerLimitAdjustedEventConsumer(
        OcppConnectionManager connectionManager,
        ILogger<PowerLimitAdjustedEventConsumer> logger)
    {
        _connectionManager = connectionManager;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PowerLimitAdjustedEvent> context)
    {
        var message = context.Message;
        var ocppFrame = OcppMessageProcessor.BuildSetChargingProfileFrame(message.AllocatedPowerKw);

        var delivered = await _connectionManager.SendFrameAsync(message.ChargerId, ocppFrame, context.CancellationToken);

        if (delivered)
        {
            _logger.LogInformation(
                "[OCPP] Đã đẩy lệnh SetChargingProfile ({PowerKw} kW) trực tiếp qua WebSocket tới trụ {ChargerId}.",
                message.AllocatedPowerKw, message.ChargerId);
        }
        else
        {
            _logger.LogInformation(
                "[OCPP] Trụ {ChargerId} chưa mở WebSocket vật lý; đã ghi nhận khung tin điều khiển ({PowerKw} kW): {Frame}",
                message.ChargerId, message.AllocatedPowerKw, ocppFrame);
        }
    }
}
