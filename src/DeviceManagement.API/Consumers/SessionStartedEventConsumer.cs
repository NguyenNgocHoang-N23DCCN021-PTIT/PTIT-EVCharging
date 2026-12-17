using DeviceManagement.API.Infrastructure;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Events;

namespace DeviceManagement.API.Consumers;

/// <summary>
/// Consumer lắng nghe sự kiện SessionStartedEvent từ SessionManagement.API.
/// Khi tài xế bắt đầu sạc, tự động chuyển trạng thái trụ sạc sang "Charging" để bản đồ hiển thị chính xác.
/// </summary>
public class SessionStartedEventConsumer : IConsumer<SessionStartedEvent>
{
    private readonly DeviceDbContext _dbContext;
    private readonly ILogger<SessionStartedEventConsumer> _logger;

    public SessionStartedEventConsumer(DeviceDbContext dbContext, ILogger<SessionStartedEventConsumer> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<SessionStartedEvent> context)
    {
        var message = context.Message;
        var isGuid = Guid.TryParse(message.ChargerId, out var parsedId);

        // Tìm trụ sạc theo Id (GUID) hoặc theo mã thân thiện Code
        var charger = await _dbContext.Chargers.FirstOrDefaultAsync(c =>
            (isGuid && c.Id == parsedId) || c.Code == message.ChargerId);

        if (charger is null)
        {
            _logger.LogWarning("Không tìm thấy trụ sạc {ChargerId} để cập nhật trạng thái Charging.", message.ChargerId);
            return;
        }

        charger.SetStatus("Charging");
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("Trụ sạc {Code} đã chuyển trạng thái sang Charging cho tài xế {UserId}.", charger.Code, message.UserId);
    }
}
