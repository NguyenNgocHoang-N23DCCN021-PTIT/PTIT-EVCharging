using Billing.API.Consumers;
using Billing.API.Infrastructure;
using Billing.API.Models;
using Billing.API.Options;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. Tích hợp chuẩn SOA (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Nạp cấu hình đơn giá và chính sách Ví từ appsettings.json (No Hardcoding)
builder.Services.Configure<BillingOptions>(
    builder.Configuration.GetSection(BillingOptions.SectionName));

// 3. Kết nối PostgreSQL độc lập (Database-per-Service)
builder.AddNpgsqlDbContext<BillingDbContext>("billing-db");

// 4. Kết nối RabbitMQ & Đăng ký các Consumers (SessionEnded + UserRegistered)
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<SessionEndedEventConsumer>();
    x.AddConsumer<UserRegisteredEventConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        var rabbitConn = builder.Configuration.GetConnectionString("rabbitmq-bus");
        if (!string.IsNullOrWhiteSpace(rabbitConn))
            cfg.Host(rabbitConn);
        cfg.ConfigureEndpoints(context);
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - Billing.API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header, Description = "Nhập chuỗi JWT Token (Driver hoặc Admin)."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, Array.Empty<string>() }
    });
});

var app = builder.Build();

// 5. Tự động áp dụng Migration với cơ chế Retry an toàn chờ PostgreSQL sẵn sàng
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    for (int retry = 1; retry <= 10; retry++)
    {
        try
        {
            db.Database.Migrate();
            logger.LogInformation("Kết nối và áp dụng Migration Billing Database thành công.");
            break;
        }
        catch (Exception ex)
        {
            if (retry == 10)
            {
                logger.LogError(ex, "Không thể kết nối tới Billing Database sau 10 lần thử.");
                throw;
            }
            logger.LogWarning("PostgreSQL đang khởi tạo ({Message})... Đợi 3s thử lại lần {Retry}/10", ex.Message, retry);
            Thread.Sleep(3000);
        }
    }
}

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==========================================
// CÁC RESTful ENDPOINT THANH TOÁN & VÍ (/api/billing)
// ==========================================

// 1. Kiểm tra số dư Ví điện tử (GET /api/billing/wallets/{userId})
app.MapGet("/api/billing/wallets/{userId}", async (string userId, BillingDbContext db) =>
{
    var wallet = await db.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
    if (wallet is null)
        return Results.NotFound(new { Message = $"Không tìm thấy Ví điện tử cho tài khoản '{userId}'." });

    return Results.Ok(new
    {
        wallet.Id,
        wallet.UserId,
        wallet.Balance,
        wallet.UpdatedAt
    });
})
.WithName("GetWalletBalance")
.WithOpenApi();

// 2. Nạp tiền vào Ví điện tử (POST /api/billing/wallets/{userId}/topup)
app.MapPost("/api/billing/wallets/{userId}/topup", async (
    string userId,
    TopUpWalletDto dto,
    IOptions<BillingOptions> billingOptions,
    BillingDbContext db) =>
{
    if (dto.Amount <= 0)
    {
        return Results.BadRequest(new { Message = "Số tiền nạp phải lớn hơn 0 VNĐ." });
    }

    var wallet = await db.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
    if (wallet is null)
    {
        wallet = new Wallet(userId, dto.Amount);
        db.Wallets.Add(wallet);
    }
    else
    {
        wallet.TopUp(dto.Amount);
    }

    await db.SaveChangesAsync();

    return Results.Ok(new
    {
        Message = $"Đã nạp thành công {dto.Amount:N0} VNĐ vào ví.",
        wallet.UserId,
        NewBalance = wallet.Balance,
        wallet.UpdatedAt
    });
})
.WithName("TopUpWallet")
.WithOpenApi();

// 3. Tra cứu danh sách hóa đơn sạc (GET /api/billing/invoices?userId=...&chargerId=...)
app.MapGet("/api/billing/invoices", async (string? userId, string? chargerId, BillingDbContext db) =>
{
    var query = db.Invoices.AsQueryable();

    if (!string.IsNullOrWhiteSpace(userId))
        query = query.Where(i => i.UserId == userId);

    if (!string.IsNullOrWhiteSpace(chargerId))
        query = query.Where(i => i.ChargerId == chargerId);

    var invoices = await query.OrderByDescending(i => i.CreatedAt).ToListAsync();
    return Results.Ok(invoices);
})
.WithName("GetInvoices")
.WithOpenApi();

// 4. Xem chi tiết một hóa đơn theo ID (GET /api/billing/invoices/{id})
app.MapGet("/api/billing/invoices/{id:guid}", async (Guid id, BillingDbContext db) =>
{
    var invoice = await db.Invoices.FindAsync(id);
    return invoice is null
        ? Results.NotFound(new { Message = $"Không tìm thấy hóa đơn '{id}'." })
        : Results.Ok(invoice);
})
.WithName("GetInvoiceById")
.WithOpenApi();

app.Run();

public record TopUpWalletDto(decimal Amount);

public partial class Program { }
