using Billing.API.Infrastructure;
using Billing.API.Models;
using Billing.API.Options;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel.Events;

namespace Billing.API.Consumers;

/// <summary>
/// Consumer lắng nghe sự kiện UserRegisteredEvent từ Identity.API.
/// Tự động cấp phát Ví điện tử kèm số dư khuyến mãi khởi nghiệp cho người dùng mới theo đúng triết lý SOA.
/// </summary>
public class UserRegisteredEventConsumer : IConsumer<UserRegisteredEvent>
{
    private readonly BillingDbContext _dbContext;
    private readonly IOptions<BillingOptions> _options;
    private readonly ILogger<UserRegisteredEventConsumer> _logger;

    public UserRegisteredEventConsumer(
        BillingDbContext dbContext,
        IOptions<BillingOptions> options,
        ILogger<UserRegisteredEventConsumer> logger)
    {
        _dbContext = dbContext;
        _options = options;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<UserRegisteredEvent> context)
    {
        var message = context.Message;
        var userIdStr = message.UserId.ToString();

        // Đảm bảo tính Idempotent: nếu ví đã tồn tại thì không tạo trùng lặp
        var exists = await _dbContext.Wallets.AnyAsync(w => w.UserId == userIdStr);
        if (exists) return;

        var initialBalance = _options.Value.InitialPromoBalance;
        var wallet = new Wallet(userIdStr, initialBalance);
        _dbContext.Wallets.Add(wallet);
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation(
            "[BILLING] Đã tự động cấp phát Ví điện tử cho tài khoản {Username} ({UserId}) với số dư khởi tạo {Balance:N0} VNĐ.",
            message.Username, userIdStr, initialBalance);
    }
}
