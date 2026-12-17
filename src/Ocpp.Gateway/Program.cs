using System.Net.WebSockets;
using System.Text;
using EventBus.Abstractions;
using EventBusRabbitMQ;
using MassTransit;
using Microsoft.OpenApi.Models;
using Ocpp.Gateway.Consumers;
using Ocpp.Gateway.Services;
using SharedKernel.Events;

var builder = WebApplication.CreateBuilder(args);

// 1. Tích hợp chuẩn SOA của Aspire (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Đăng ký bộ quản lý kết nối WebSocket phần cứng dạng Singleton
builder.Services.AddSingleton<OcppConnectionManager>();

// 3. Kết nối RabbitMQ (Phát ChargerConnectedEvent & Lắng nghe PowerLimitAdjustedEvent)
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<PowerLimitAdjustedEventConsumer>();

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
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - Ocpp.Gateway", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header, Description = "Nhập chuỗi JWT Token vai trò Admin."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, Array.Empty<string>() }
    });
});

var app = builder.Build();

app.MapDefaultEndpoints();

// Bật hỗ trợ giao thức WebSockets cho trụ sạc phần cứng kết nối theo chuẩn OCPP 1.6-J
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==========================================
// 1. ENDPOINT WEBSOCKET PHẦN CỨNG CHUẨN OCPP 1.6-J (/ws/ocpp/{chargerId})
// ==========================================
app.Map("/ws/ocpp/{chargerId}", async (
    string chargerId,
    HttpContext httpContext,
    OcppConnectionManager connectionManager,
    IEventBus eventBus,
    ILogger<Program> logger) =>
{
    if (!httpContext.WebSockets.IsWebSocketRequest)
    {
        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        await httpContext.Response.WriteAsync("Endpoint này chỉ chấp nhận kết nối WebSocket chuẩn OCPP 1.6-J.");
        return;
    }

    using var webSocket = await httpContext.WebSockets.AcceptWebSocketAsync("ocpp1.6");
    connectionManager.Register(chargerId, webSocket);
    logger.LogInformation("[OCPP] Trụ sạc phần cứng '{ChargerId}' đã thiết lập kết nối WebSocket.", chargerId);

    var buffer = new byte[4096];
    try
    {
        while (webSocket.State == WebSocketState.Open)
        {
            var receiveResult = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), httpContext.RequestAborted);
            if (receiveResult.MessageType == WebSocketMessageType.Close)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed by charger", httpContext.RequestAborted);
                break;
            }

            var incomingFrame = Encoding.UTF8.GetString(buffer, 0, receiveResult.Count);
            var processed = OcppMessageProcessor.ProcessIncomingFrame(chargerId, incomingFrame);

            // Nếu trụ gửi BootNotification, phát sự kiện ChargerConnectedEvent sang DeviceManagement.API
            if (processed.ShouldPublishConnectedEvent)
            {
                var chargerGuid = Guid.TryParse(chargerId, out var parsed) ? parsed : Guid.NewGuid();
                await eventBus.PublishAsync(new ChargerConnectedEvent(chargerGuid, chargerId));
            }

            var responseBytes = Encoding.UTF8.GetBytes(processed.ResponseFrame);
            await webSocket.SendAsync(new ArraySegment<byte>(responseBytes), WebSocketMessageType.Text, true, httpContext.RequestAborted);
        }
    }
    finally
    {
        connectionManager.Unregister(chargerId);
        logger.LogInformation("[OCPP] Trụ sạc '{ChargerId}' đã ngắt kết nối WebSocket.", chargerId);
    }
});

// ==========================================
// 2. CÁC RESTful ENDPOINT QUẢN TRỊ & GIẢ LẬP OCPP (/api/ocpp)
// ==========================================

// Xem danh sách các trụ sạc đang giữ kết nối WebSocket OCPP
app.MapGet("/api/ocpp/chargers/connected", (OcppConnectionManager connectionManager) =>
{
    var connected = connectionManager.GetConnectedChargers();
    return Results.Ok(new { TotalConnected = connected.Count, Chargers = connected });
})
.WithName("GetConnectedOcppChargers")
.WithOpenApi();

// Giả lập trụ sạc gửi BootNotification kết nối vào hệ thống
app.MapPost("/api/ocpp/simulate-connection", async (string chargerName, IEventBus eventBus) =>
{
    if (string.IsNullOrWhiteSpace(chargerName))
        return Results.BadRequest(new { Message = "Tên trụ sạc không được để trống." });

    var chargerId = Guid.NewGuid();
    var connectedEvent = new ChargerConnectedEvent(chargerId, chargerName.Trim());
    await eventBus.PublishAsync(connectedEvent);

    return Results.Ok(new
    {
        Message = "Đã phát sự kiện kết nối trụ sạc lên RabbitMQ thành công!",
        EventData = connectedEvent
    });
})
.WithName("SimulateConnection")
.WithOpenApi();

// Giả lập xử lý một khung tin JSON-RPC OCPP 1.6-J qua HTTP để dễ dàng kiểm thử bằng Swagger/Postman
app.MapPost("/api/ocpp/simulate-frame", async (SimulateOcppFrameDto dto, IEventBus eventBus) =>
{
    var processed = OcppMessageProcessor.ProcessIncomingFrame(dto.ChargerId, dto.RawFrame);
    if (processed.ShouldPublishConnectedEvent)
    {
        var chargerGuid = Guid.TryParse(dto.ChargerId, out var parsed) ? parsed : Guid.NewGuid();
        await eventBus.PublishAsync(new ChargerConnectedEvent(chargerGuid, dto.ChargerId));
    }

    return Results.Ok(new
    {
        dto.ChargerId,
        processed.Action,
        ResponseFrame = processed.ResponseFrame
    });
})
.WithName("SimulateOcppFrame")
.WithOpenApi();

app.Run();

public record SimulateOcppFrameDto(string ChargerId, string RawFrame);

public partial class Program { }
