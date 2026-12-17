using Billing.API.Infrastructure;
using Billing.API.Models;
using Billing.API.Options;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel.Events;

namespace Billing.API.Consumers;

/// <summary>
/// Consumer lắng nghe SessionEndedEvent từ SessionManagement.API qua RabbitMQ.
/// Thực hiện lập hóa đơn theo đơn giá cấu hình, trừ tiền trong Ví điện tử và phát sự kiện kết quả thanh toán.
/// </summary>
public class SessionEndedEventConsumer : IConsumer<SessionEndedEvent>
{
    private readonly BillingDbContext _dbContext;
    private readonly IOptions<BillingOptions> _options;
    private readonly ILogger<SessionEndedEventConsumer> _logger;

    public SessionEndedEventConsumer(
        BillingDbContext dbContext,
        IOptions<BillingOptions> options,
        ILogger<SessionEndedEventConsumer> logger)
    {
        _dbContext = dbContext;
        _options = options;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<SessionEndedEvent> context)
    {
        var message = context.Message;
        var billingConfig = _options.Value;
        var walletOwnerId = string.IsNullOrWhiteSpace(message.UserId) ? message.ChargerId : message.UserId;

        // 1. Lập hóa đơn theo đơn giá và mức phí tối thiểu nạp từ appsettings.json (No Hardcoding)
        var invoice = new Invoice(
            message.ChargerId,
            message.DurationMinutes,
            billingConfig.PricePerMinute,
            walletOwnerId,
            message.EnergyKWh,
            billingConfig.MinimumChargeAmount);

        _dbContext.Invoices.Add(invoice);

        // 2. Tìm Ví điện tử của tài xế; nếu chưa có thì cấp phát ví khuyến mãi khởi nghiệp theo cấu hình
        var wallet = await _dbContext.Wallets.FirstOrDefaultAsync(w => w.UserId == walletOwnerId);
        if (wallet == null)
        {
            wallet = new Wallet(walletOwnerId, billingConfig.InitialPromoBalance);
            _dbContext.Wallets.Add(wallet);
        }

        // 3. Thử trừ tiền trong Ví (xử lý lỗi nhẹ nhàng nếu không đủ số dư để không làm treo Queue RabbitMQ)
        if (wallet.TryDeduct(invoice.TotalAmount))
        {
            invoice.MarkAsPaid();
            await _dbContext.SaveChangesAsync();

            // Phát sự kiện thanh toán thành công sang Notification.API
            await context.Publish(new PaymentCompletedEvent(
                message.ChargerId,
                invoice.TotalAmount,
                walletOwnerId,
                wallet.Balance));

            _logger.LogInformation(
                "[BILLING] Thanh toán thành công | Trụ {ChargerId} | User {UserId} | Hóa đơn: {Amount:N0} VNĐ | Số dư còn lại: {Balance:N0} VNĐ",
                message.ChargerId, walletOwnerId, invoice.TotalAmount, wallet.Balance);
        }
        else
        {
            invoice.MarkAsUnpaid();
            await _dbContext.SaveChangesAsync();

            var reason = $"Số dư hiện tại ({wallet.Balance:N0} VNĐ) không đủ để thanh toán hóa đơn {invoice.TotalAmount:N0} VNĐ.";
            await context.Publish(new PaymentFailedEvent(
                message.ChargerId,
                walletOwnerId,
                invoice.TotalAmount,
                reason));

            _logger.LogWarning(
                "[BILLING] Thanh toán thất bại | Trụ {ChargerId} | User {UserId} | Lý do: {Reason}",
                message.ChargerId, walletOwnerId, reason);
        }
    }
}
