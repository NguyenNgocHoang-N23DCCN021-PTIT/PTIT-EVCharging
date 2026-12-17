using System.Text.Json;
using EventBus.Abstractions;
using EventBusRabbitMQ;
using MassTransit;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using SessionManagement.API.Hubs;
using SessionManagement.API.Options;
using SessionManagement.API.Workers;
using SharedKernel.Events;

var builder = WebApplication.CreateBuilder(args);

// 1. Tích hợp chuẩn SOA (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Nạp cấu hình giả lập sạc từ appsettings.json (No Hardcoding)
builder.Services.Configure<SimulationOptions>(
    builder.Configuration.GetSection(SimulationOptions.SectionName));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - SessionManagement.API", Version = "v1" });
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

// 3. Kết nối Redis In-Memory để đọc/ghi trạng thái phiên sạc với độ trễ cực thấp
builder.AddRedisDistributedCache("redis-cache");

// 4. Cấu hình MassTransit/RabbitMQ để phát sự kiện SessionStartedEvent & SessionEndedEvent
builder.Services.AddMassTransit(x =>
{
    x.UsingRabbitMq((context, cfg) =>
    {
        var rabbitConn = builder.Configuration.GetConnectionString("rabbitmq-bus");
        if (!string.IsNullOrWhiteSpace(rabbitConn))
            cfg.Host(rabbitConn);
    });
});
builder.Services.AddScoped<IEventBus, RabbitMQEventBus>();

// 5. Đăng ký SignalR Hub và Background Worker đẩy dữ liệu Real-time
builder.Services.AddSignalR();
builder.Services.AddHostedService<ChargingSimulationWorker>();

var app = builder.Build();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==========================================
// CÁC RESTful ENDPOINT QUẢN LÝ PHIÊN SẠC (/api/sessions)
// ==========================================

// 1. BẮT ĐẦU PHIÊN SẠC (POST /api/sessions/start)
app.MapPost("/api/sessions/start", async (
    string chargerId,
    string? userId,
    HttpContext httpContext,
    IDistributedCache cache,
    IEventBus eventBus,
    IOptions<SimulationOptions> simOptions) =>
{
    if (string.IsNullOrWhiteSpace(chargerId))
    {
        return Results.BadRequest(new { Message = "Mã trụ sạc (chargerId) không được để trống." });
    }

    var cacheKey = $"Session_{chargerId}";
    var existing = await cache.GetStringAsync(cacheKey);
    if (!string.IsNullOrEmpty(existing))
    {
        return Results.Conflict(new { Message = $"Trụ sạc '{chargerId}' hiện đang có phiên sạc đang hoạt động!" });
    }

    // Ưu tiên lấy UserId đã được API Gateway xác thực từ JWT (Header X-User-Id), sau đó tới tham số query, cuối cùng là chargerId
    var resolvedUserId = httpContext.Request.Headers["X-User-Id"].FirstOrDefault()
                         ?? (string.IsNullOrWhiteSpace(userId) ? chargerId : userId.Trim());

    var startTime = DateTime.UtcNow;
    var sessionState = new ActiveSessionState(chargerId, resolvedUserId, startTime, simOptions.Value.EstimatedPowerKw);

    // Lưu trạng thái JSON vào Redis kèm thời gian hết hạn trượt tối đa 24 giờ tránh rò rỉ bộ nhớ
    await cache.SetStringAsync(
        cacheKey,
        JsonSerializer.Serialize(sessionState),
        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24) });

    // Phát sự kiện bất đồng bộ sang DeviceManagement (đổi trạng thái Charging) & SmartCharging (cân bằng tải)
    await eventBus.PublishAsync(new SessionStartedEvent(chargerId, resolvedUserId, startTime));

    return Results.Ok(new
    {
        ChargerId = chargerId,
        UserId = resolvedUserId,
        StartTime = startTime,
        Message = "Đã bắt đầu bơm điện và đồng bộ sự kiện lên hệ thống!"
    });
})
.WithName("StartSession")
.WithOpenApi();

// 2. XEM TRẠNG THÁI PHIÊN SẠC ĐANG CHẠY (GET /api/sessions/{chargerId})
app.MapGet("/api/sessions/{chargerId}", async (string chargerId, IDistributedCache cache, IOptions<SimulationOptions> simOptions) =>
{
    var raw = await cache.GetStringAsync($"Session_{chargerId}");
    if (string.IsNullOrEmpty(raw))
    {
        return Results.NotFound(new { Message = $"Không có phiên sạc nào đang chạy tại trụ '{chargerId}'." });
    }

    var session = ParseSessionState(chargerId, raw, simOptions.Value.EstimatedPowerKw);
    var elapsedMinutes = Math.Round((DateTime.UtcNow - session.StartTimeUtc).TotalMinutes, 2);
    var estimatedKWh = Math.Round((elapsedMinutes / 60.0) * session.EstimatedPowerKw, 3);

    return Results.Ok(new
    {
        session.ChargerId,
        session.UserId,
        session.StartTimeUtc,
        ElapsedMinutes = elapsedMinutes,
        EstimatedEnergyKWh = estimatedKWh,
        Status = "Charging"
    });
})
.WithName("GetActiveSession")
.WithOpenApi();

// 3. KẾT THÚC PHIÊN SẠC (POST /api/sessions/stop)
app.MapPost("/api/sessions/stop", async (
    string chargerId,
    IDistributedCache cache,
    IEventBus eventBus,
    IOptions<SimulationOptions> simOptions) =>
{
    var cacheKey = $"Session_{chargerId}";
    var raw = await cache.GetStringAsync(cacheKey);

    if (string.IsNullOrEmpty(raw))
    {
        return Results.BadRequest(new { Message = "Lỗi: Không tìm thấy phiên sạc nào đang chạy cho trạm này!" });
    }

    var session = ParseSessionState(chargerId, raw, simOptions.Value.EstimatedPowerKw);
    var endTime = DateTime.UtcNow;
    var durationMinutes = Math.Max(0.01, (endTime - session.StartTimeUtc).TotalMinutes);
    var energyKWh = Math.Round((durationMinutes / 60.0) * session.EstimatedPowerKw, 3);

    // Xóa Key khỏi Redis ngay lập tức để giải phóng RAM và mở khóa trụ sạc
    await cache.RemoveAsync(cacheKey);

    // Phát sự kiện SessionEndedEvent mang đủ thông tin sang Billing, DeviceManagement và SmartCharging
    var sessionEndedEvent = new SessionEndedEvent(chargerId, durationMinutes, session.UserId, energyKWh);
    await eventBus.PublishAsync(sessionEndedEvent);

    return Results.Ok(new
    {
        ChargerId = chargerId,
        UserId = session.UserId,
        DurationMinutes = Math.Round(durationMinutes, 2),
        EnergyKWh = energyKWh,
        Message = "Đã dừng sạc thành công & Gửi thông tin tính tiền xong!"
    });
})
.WithName("StopSession")
.WithOpenApi();

// Ánh xạ điểm kết nối SignalR WebSockets
app.MapHub<ChargingHub>("/hubs/charging");

app.Run();

// Hàm hỗ trợ đọc dữ liệu Redis (tương thích cả định dạng JSON mới và chuỗi ISO 8601 cũ)
static ActiveSessionState ParseSessionState(string chargerId, string rawValue, double defaultPowerKw)
{
    if (rawValue.TrimStart().StartsWith('{'))
    {
        var parsed = JsonSerializer.Deserialize<ActiveSessionState>(rawValue);
        if (parsed is not null) return parsed;
    }

    var legacyStart = DateTime.Parse(rawValue).ToUniversalTime();
    return new ActiveSessionState(chargerId, chargerId, legacyStart, defaultPowerKw);
}

public record ActiveSessionState(string ChargerId, string UserId, DateTime StartTimeUtc, double EstimatedPowerKw);

public partial class Program { }
