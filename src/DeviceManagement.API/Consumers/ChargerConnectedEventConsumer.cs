using DeviceManagement.API.Infrastructure;
using DeviceManagement.API.Models;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Events;

namespace DeviceManagement.API.Consumers;

/// <summary>
/// Consumer lắng nghe sự kiện ChargerConnectedEvent từ Ocpp.Gateway qua RabbitMQ.
/// Tự động đăng ký mới hoặc chuyển trạng thái trụ sạc sang "Connected" trong PostgreSQL.
/// </summary>
public class ChargerConnectedEventConsumer : IConsumer<ChargerConnectedEvent>
{
    private readonly DeviceDbContext _dbContext;
    private readonly ILogger<ChargerConnectedEventConsumer> _logger;

    public ChargerConnectedEventConsumer(DeviceDbContext dbContext, ILogger<ChargerConnectedEventConsumer> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<ChargerConnectedEvent> context)
    {
        var eventData = context.Message;

        var existingCharger = await _dbContext.Chargers
            .FirstOrDefaultAsync(c => c.Id == eventData.ChargerId || c.Code == eventData.ChargerName);

        if (existingCharger == null)
        {
            var newCharger = new Charger(eventData.ChargerId, eventData.ChargerName);
            _dbContext.Chargers.Add(newCharger);
        }
        else
        {
            existingCharger.SetStatus("Connected");
        }

        await _dbContext.SaveChangesAsync();

        _logger.LogInformation(
            "[RabbitMQ] Trụ sạc {ChargerName} ({ChargerId}) đã kết nối phần cứng và đồng bộ vào DeviceDB.",
            eventData.ChargerName, eventData.ChargerId);
    }
}
