using MassTransit;
using Microsoft.Extensions.Options;
using Notification.API.Options;
using Notification.API.Services;
using SharedKernel.Events;

namespace Notification.API.Consumers;

/// <summary>
/// Consumer lắng nghe PaymentCompletedEvent để bắn Push Notification xác nhận hóa đơn đã thanh toán.
/// </summary>
public class PaymentCompletedEventConsumer : IConsumer<PaymentCompletedEvent>
{
    private readonly NotificationStore _store;
    private readonly IOptions<NotificationOptions> _options;
    private readonly ILogger<PaymentCompletedEventConsumer> _logger;

    public PaymentCompletedEventConsumer(
        NotificationStore store,
        IOptions<NotificationOptions> options,
        ILogger<PaymentCompletedEventConsumer> logger)
    {
        _store = store;
        _options = options;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentCompletedEvent> context)
    {
        var message = context.Message;
        var recipient = string.IsNullOrWhiteSpace(message.UserId) ? message.ChargerId : message.UserId;

        if (_options.Value.SimulatedDispatchDelayMs > 0)
            await Task.Delay(_options.Value.SimulatedDispatchDelayMs, context.CancellationToken);

        var content = $"Xe tại trụ {message.ChargerId} đã sạc xong! Ví đã thanh toán {message.AmountDeducted:N0} VNĐ (Số dư còn lại: {message.RemainingBalance:N0} VNĐ).";
        _store.Add(recipient, "PushNotification", "Billing", "Thanh toán phiên sạc thành công", content);

        _logger.LogInformation("[NOTIFICATION] TING TING! Gửi tới {Recipient}: {Content}", recipient, content);
    }
}

/// <summary>
/// Consumer lắng nghe PaymentFailedEvent để cảnh báo tài xế nạp thêm tiền vào Ví.
/// </summary>
public class PaymentFailedEventConsumer : IConsumer<PaymentFailedEvent>
{
    private readonly NotificationStore _store;
    private readonly ILogger<PaymentFailedEventConsumer> _logger;

    public PaymentFailedEventConsumer(NotificationStore store, ILogger<PaymentFailedEventConsumer> logger)
    {
        _store = store;
        _logger = logger;
    }

    public Task Consume(ConsumeContext<PaymentFailedEvent> context)
    {
        var message = context.Message;
        var content = $"Thanh toán {message.AmountDue:N0} VNĐ tại trụ {message.ChargerId} thất bại. {message.Reason}";
        _store.Add(message.UserId, "PushNotification", "BillingAlert", "Cảnh báo số dư Ví không đủ", content);

        _logger.LogWarning("[NOTIFICATION] Cảnh báo tới {UserId}: {Content}", message.UserId, content);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Consumer lắng nghe UserRegisteredEvent để gửi lời chào mừng và thông báo tặng Ví điện tử khởi nghiệp.
/// </summary>
public class UserRegisteredEventConsumer : IConsumer<UserRegisteredEvent>
{
    private readonly NotificationStore _store;
    private readonly ILogger<UserRegisteredEventConsumer> _logger;

    public UserRegisteredEventConsumer(NotificationStore store, ILogger<UserRegisteredEventConsumer> logger)
    {
        _store = store;
        _logger = logger;
    }

    public Task Consume(ConsumeContext<UserRegisteredEvent> context)
    {
        var message = context.Message;
        var content = $"Chào mừng {message.Username} gia nhập hệ sinh thái trạm sạc EV! Ví điện tử của bạn đã được kích hoạt.";
        _store.Add(message.UserId.ToString(), "Email", "Onboarding", "Chào mừng thành viên mới", content);

        _logger.LogInformation("[NOTIFICATION] Gửi Email chào mừng tới {Email} ({Username}).", message.Email, message.Username);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Consumer lắng nghe PowerLimitAdjustedEvent từ SmartCharging.API để thông báo điều tiết công suất giờ cao điểm.
/// </summary>
public class PowerLimitAdjustedEventConsumer : IConsumer<PowerLimitAdjustedEvent>
{
    private readonly NotificationStore _store;
    private readonly ILogger<PowerLimitAdjustedEventConsumer> _logger;

    public PowerLimitAdjustedEventConsumer(NotificationStore store, ILogger<PowerLimitAdjustedEventConsumer> logger)
    {
        _store = store;
        _logger = logger;
    }

    public Task Consume(ConsumeContext<PowerLimitAdjustedEvent> context)
    {
        var message = context.Message;
        var content = $"Hệ thống cân bằng tải đã điều chỉnh công suất trụ {message.ChargerId} thành {message.AllocatedPowerKw} kW ({message.ActiveChargersCount} xe đang sạc đồng thời).";
        _store.Add(message.ChargerId, "SystemAlert", "SmartCharging", "Điều tiết công suất sạc", content);

        _logger.LogInformation("[NOTIFICATION] {Content}", content);
        return Task.CompletedTask;
    }
}
