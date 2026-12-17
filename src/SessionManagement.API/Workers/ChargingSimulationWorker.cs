using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using SessionManagement.API.Hubs;
using SessionManagement.API.Options;

namespace SessionManagement.API.Workers;

/// <summary>
/// Tiến trình chạy ngầm (Background Service) giả lập phần cứng trụ sạc đẩy thông số đo đạc (Telemetry)
/// qua SignalR WebSockets. Toàn bộ thông số được nạp từ IOptions&lt;SimulationOptions&gt; (không gán cứng).
/// </summary>
public class ChargingSimulationWorker : BackgroundService
{
    private readonly IHubContext<ChargingHub> _hubContext;
    private readonly IOptions<SimulationOptions> _options;
    private readonly ILogger<ChargingSimulationWorker> _logger;

    private double _currentKWh = 5.2;
    private int _batteryPercent = 35;

    public ChargingSimulationWorker(
        IHubContext<ChargingHub> hubContext,
        IOptions<SimulationOptions> options,
        ILogger<ChargingSimulationWorker> logger)
    {
        _hubContext = hubContext;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = _options.Value;
        if (!config.Enabled)
        {
            _logger.LogInformation("Charging Simulation Worker đã bị tắt qua cấu hình ChargingSimulation:Enabled = false.");
            return;
        }

        _logger.LogInformation(
            "Charging Simulation Worker đã khởi động cho trụ {ChargerId}, chu kỳ {Interval}s.",
            config.DefaultSimulatedChargerId, config.IntervalSeconds);

        var delayMs = Math.Max(1, config.IntervalSeconds) * 1000;

        while (!stoppingToken.IsCancellationRequested)
        {
            // Sử dụng Random.Shared an toàn đa luồng của .NET 8
            double voltage = Math.Round(config.BaseVoltage + Random.Shared.NextDouble() * config.VoltageVariance, 1);
            double current = Math.Round(config.BaseCurrent + Random.Shared.NextDouble() * config.CurrentVariance, 1);
            double powerKw = Math.Round((voltage * current) / 1000.0, 2);

            _currentKWh = Math.Round(_currentKWh + config.KWhIncrementPerTick, 2);
            if (_batteryPercent < 100 && Random.Shared.Next(0, 3) == 0)
            {
                _batteryPercent += 1;
            }

            var telemetryData = new
            {
                ChargerId = config.DefaultSimulatedChargerId,
                Voltage = voltage,
                Current = current,
                Power = powerKw,
                TotalKWh = _currentKWh,
                BatterySoC = _batteryPercent,
                Timestamp = DateTime.UtcNow
            };

            // Đẩy thông số tới đúng nhóm Client đang theo dõi trụ sạc tương ứng
            await _hubContext.Clients.Group(config.DefaultSimulatedChargerId)
                .SendAsync("ReceiveChargingMetrics", telemetryData, stoppingToken);

            _logger.LogInformation(
                "[SignalR Push] Trụ {Charger}: {Power} kW | {SoC}% Pin | {KWh} kWh",
                config.DefaultSimulatedChargerId, powerKw, _batteryPercent, _currentKWh);

            await Task.Delay(delayMs, stoppingToken);
        }
    }
}
