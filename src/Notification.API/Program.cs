using MassTransit;
using Microsoft.OpenApi.Models;
using Notification.API.Consumers;
using Notification.API.Options;
using Notification.API.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Kế thừa cấu hình SOA chuẩn Aspire (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Nạp cấu hình Notification từ appsettings.json (No Hardcoding)
builder.Services.Configure<NotificationOptions>(
    builder.Configuration.GetSection(NotificationOptions.SectionName));

// 3. Kho lưu trữ lịch sử thông báo an toàn đa luồng
builder.Services.AddSingleton<NotificationStore>();

// 4. Đăng ký các Consumers lắng nghe chuỗi sự kiện toàn hệ sinh thái trên RabbitMQ
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<PaymentCompletedEventConsumer>();
    x.AddConsumer<PaymentFailedEventConsumer>();
    x.AddConsumer<UserRegisteredEventConsumer>();
    x.AddConsumer<PowerLimitAdjustedEventConsumer>();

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
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - Notification.API", Version = "v1" });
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

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==========================================
// CÁC RESTful ENDPOINT TRA CỨU THÔNG BÁO (/api/notifications)
// ==========================================

app.MapGet("/", () => Results.Ok(new { Service = "Notification.API", Status = "Running" }));

// 1. Lấy danh sách thông báo gần đây nhất (Admin / Giám sát hệ thống)
app.MapGet("/api/notifications", (int? limit, NotificationStore store) =>
{
    var records = store.GetRecent(limit ?? 50);
    return Results.Ok(new { Total = records.Count, Notifications = records });
})
.WithName("GetNotifications")
.WithOpenApi();

// 2. Lấy danh sách thông báo dành riêng cho một người dùng hoặc trụ sạc
app.MapGet("/api/notifications/{recipientId}", (string recipientId, NotificationStore store) =>
{
    var records = store.GetByRecipient(recipientId);
    return Results.Ok(new { RecipientId = recipientId, Total = records.Count, Notifications = records });
})
.WithName("GetNotificationsByRecipient")
.WithOpenApi();

app.Run();

public partial class Program { }
