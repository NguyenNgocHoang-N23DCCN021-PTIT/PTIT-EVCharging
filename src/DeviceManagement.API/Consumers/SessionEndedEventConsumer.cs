using DeviceManagement.API.Infrastructure;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Events;

namespace DeviceManagement.API.Consumers;

/// <summary>
/// Consumer lắng nghe sự kiện SessionEndedEvent từ SessionManagement.API.
/// Khi phiên sạc kết thúc, tự động giải phóng trụ sạc về trạng thái "Available" để xe tiếp theo có thể sạc.
/// </summary>
public class SessionEndedEventConsumer : IConsumer<SessionEndedEvent>
{
    private readonly DeviceDbContext _dbContext;
    private readonly ILogger<SessionEndedEventConsumer> _logger;

    public SessionEndedEventConsumer(DeviceDbContext dbContext, ILogger<SessionEndedEventConsumer> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<SessionEndedEvent> context)
    {
        var message = context.Message;
        var isGuid = Guid.TryParse(message.ChargerId, out var parsedId);

        var charger = await _dbContext.Chargers.FirstOrDefaultAsync(c =>
            (isGuid && c.Id == parsedId) || c.Code == message.ChargerId);

        if (charger is null)
        {
            _logger.LogWarning("Không tìm thấy trụ sạc {ChargerId} để giải phóng về Available.", message.ChargerId);
            return;
        }

        charger.SetStatus("Available");
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("Trụ sạc {Code} đã kết thúc phiên sạc và chuyển về trạng thái Available.", charger.Code);
    }
}
