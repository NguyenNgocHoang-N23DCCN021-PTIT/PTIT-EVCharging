using EventBus.Abstractions;
using EventBusRabbitMQ;
using MassTransit;
using Microsoft.OpenApi.Models;
using SharedKernel.Events;
using SmartCharging.API.Consumers;
using SmartCharging.API.Options;
using SmartCharging.API.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Tích hợp chuẩn SOA của Aspire (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Nạp giới hạn công suất lưới điện từ appsettings.json (No Hardcoding)
builder.Services.Configure<SmartChargingOptions>(
    builder.Configuration.GetSection(SmartChargingOptions.SectionName));

// 3. Đăng ký Động cơ cân bằng tải dạng Singleton để đồng bộ trạng thái tải toàn trạm
builder.Services.AddSingleton<LoadBalancingEngine>();

// 4. Kết nối RabbitMQ lắng nghe sự kiện bắt đầu/kết thúc phiên sạc và phát lệnh điều chỉnh công suất
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<SessionStartedEventConsumer>();
    x.AddConsumer<SessionEndedEventConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        var rabbitConn = builder.Configuration.GetConnectionString("rabbitmq-bus");
        if (!string.IsNullOrWhiteSpace(rabbitConn))
            cfg.Host(rabbitConn);
        cfg.ConfigureEndpoints(context);
    });
});
builder.Services.AddScoped<IEventBus, RabbitMQEventBus>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - SmartCharging.API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header, Description = "Nhập chuỗi JWT Token (GET: Driver/Admin, PUT/POST: Admin)."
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
// CÁC RESTful ENDPOINT QUẢN LÝ CÂN BẰNG TẢI (/api/smart-charging)
// ==========================================

// 1. Xem trạng thái tải lưới điện và công suất cấp phát cho từng trụ đang sạc
app.MapGet("/api/smart-charging/status", (LoadBalancingEngine engine) =>
{
    return Results.Ok(engine.GetSnapshot());
})
.WithName("GetSmartChargingStatus")
.WithOpenApi();

// 2. Điều chỉnh giới hạn công suất toàn trạm (ví dụ giờ cao điểm điện lực) và phát lệnh điều tiết ngay
app.MapPut("/api/smart-charging/grid-limit", async (
    UpdateGridLimitDto dto,
    LoadBalancingEngine engine,
    IEventBus eventBus) =>
{
    if (dto.MaxStationPowerKw <= 0)
    {
        return Results.BadRequest(new { Message = "Công suất giới hạn toàn trạm phải lớn hơn 0 kW." });
    }

    var allocations = engine.UpdateStationGridLimit(dto.MaxStationPowerKw);
    foreach (var item in allocations)
    {
        await eventBus.PublishAsync(new PowerLimitAdjustedEvent(
            item.ChargerId,
            item.AllocatedPowerKw,
            item.ActiveChargersCount,
            item.StationGridLimitKw));
    }

    return Results.Ok(new
    {
        Message = $"Đã cập nhật giới hạn lưới điện trạm thành {dto.MaxStationPowerKw} kW.",
        Snapshot = engine.GetSnapshot()
    });
})
.WithName("UpdateGridLimit")
.WithOpenApi();

// 3. Kích hoạt cân bằng tải thủ công
app.MapPost("/api/smart-charging/rebalance", async (LoadBalancingEngine engine, IEventBus eventBus) =>
{
    var allocations = engine.Rebalance();
    foreach (var item in allocations)
    {
        await eventBus.PublishAsync(new PowerLimitAdjustedEvent(
            item.ChargerId,
            item.AllocatedPowerKw,
            item.ActiveChargersCount,
            item.StationGridLimitKw));
    }

    return Results.Ok(new
    {
        Message = "Đã thực hiện cân bằng tải và phát sóng giới hạn công suất mới.",
        Snapshot = engine.GetSnapshot()
    });
})
.WithName("TriggerRebalance")
.WithOpenApi();

app.Run();

public record UpdateGridLimitDto(double MaxStationPowerKw);

public partial class Program { }
