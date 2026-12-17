using DeviceManagement.API.Consumers;
using DeviceManagement.API.Infrastructure;
using DeviceManagement.API.Models;
using DeviceManagement.API.Options;
using DeviceManagement.API.Services;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. Tích hợp chuẩn SOA của Aspire (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. Nạp cấu hình bán kính tìm kiếm và dữ liệu mẫu từ appsettings.json (No Hardcoding)
builder.Services.Configure<DeviceCatalogOptions>(
    builder.Configuration.GetSection(DeviceCatalogOptions.SectionName));

// 3. Kết nối PostgreSQL độc lập (Database-per-Service)
builder.AddNpgsqlDbContext<DeviceDbContext>("device-db");

// 4. Đăng ký các MassTransit Consumers lắng nghe trạng thái phần cứng & vòng đời phiên sạc
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<ChargerConnectedEventConsumer>();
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

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "EV Charging - DeviceManagement.API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        In = ParameterLocation.Header, Description = "Nhập chuỗi JWT Token để gọi các endpoint quản trị."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, Array.Empty<string>() }
    });
});

var app = builder.Build();

// 5. Tự động áp dụng Migration với cơ chế Retry an toàn + Seed trạm sạc mẫu từ cấu hình
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<DeviceDbContext>();
    var options = scope.ServiceProvider.GetRequiredService<IOptions<DeviceCatalogOptions>>().Value;
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    for (int retry = 1; retry <= 10; retry++)
    {
        try
        {
            dbContext.Database.Migrate();

            // Nếu bảng Chargers còn trống, nạp các trạm sạc mẫu từ appsettings.json
            if (!dbContext.Chargers.Any() && options.SeedChargers.Count > 0)
            {
                foreach (var seed in options.SeedChargers)
                {
                    dbContext.Chargers.Add(new Charger(
                        seed.Name,
                        seed.Code,
                        seed.Latitude,
                        seed.Longitude,
                        seed.Address,
                        seed.PowerKw,
                        seed.ConnectorType));
                }
                dbContext.SaveChanges();
                logger.LogInformation("Đã khởi tạo {Count} trạm sạc mẫu từ cấu hình DeviceCatalog.", options.SeedChargers.Count);
            }

            logger.LogInformation("Database DeviceManagement đã sẵn sàng.");
            break;
        }
        catch (Exception ex)
        {
            if (retry == 10)
            {
                logger.LogError(ex, "Không thể kết nối Device Database sau 10 lần thử.");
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
// CÁC RESTful ENDPOINT QUẢN LÝ TRẠM SẠC (/api/devices)
// ==========================================

// 1. Lấy danh sách toàn bộ trụ sạc (hỗ trợ lọc theo ?status=Available)
app.MapGet("/api/devices", async (string? status, DeviceDbContext db) =>
{
    var query = db.Chargers.AsQueryable();
    if (!string.IsNullOrWhiteSpace(status))
    {
        query = query.Where(c => c.Status.ToLower() == status.Trim().ToLower());
    }

    var chargers = await query.OrderBy(c => c.Name).ToListAsync();
    return Results.Ok(chargers);
})
.WithName("GetDevices")
.WithOpenApi();

// 2. Tìm trạm sạc gần nhất theo tọa độ GPS và bán kính km (Haversine Geo-Spatial Search)
app.MapGet("/api/devices/nearby", async (
    double lat,
    double lng,
    double? radiusKm,
    IOptions<DeviceCatalogOptions> options,
    DeviceDbContext db) =>
{
    if (lat is < -90 or > 90 || lng is < -180 or > 180)
    {
        return Results.BadRequest(new { Message = "Tọa độ GPS không hợp lệ (lat: [-90, 90], lng: [-180, 180])." });
    }

    var searchRadius = radiusKm is > 0 ? radiusKm.Value : options.Value.DefaultSearchRadiusKm;
    var allChargers = await db.Chargers.ToListAsync();

    var nearby = allChargers
        .Select(c => new
        {
            c.Id,
            c.Code,
            c.Name,
            c.Status,
            c.Latitude,
            c.Longitude,
            c.Address,
            c.PowerKw,
            c.ConnectorType,
            DistanceKm = GeoDistanceCalculator.CalculateDistanceKm(lat, lng, c.Latitude, c.Longitude)
        })
        .Where(x => x.DistanceKm <= searchRadius)
        .OrderBy(x => x.DistanceKm)
        .ToList();

    return Results.Ok(new
    {
        SearchCenter = new { Latitude = lat, Longitude = lng },
        RadiusKm = searchRadius,
        TotalFound = nearby.Count,
        Stations = nearby
    });
})
.WithName("GetNearbyDevices")
.WithOpenApi();

// 3. Xem chi tiết một trụ sạc theo GUID hoặc Mã trụ (Code)
app.MapGet("/api/devices/{idOrCode}", async (string idOrCode, DeviceDbContext db) =>
{
    var isGuid = Guid.TryParse(idOrCode, out var guid);
    var charger = await db.Chargers.FirstOrDefaultAsync(c =>
        (isGuid && c.Id == guid) || c.Code == idOrCode);

    return charger is null ? Results.NotFound(new { Message = $"Không tìm thấy trụ sạc '{idOrCode}'." }) : Results.Ok(charger);
})
.WithName("GetDeviceById")
.WithOpenApi();

// 4. Thêm mới trụ sạc (Admin)
app.MapPost("/api/devices", async (CreateChargerDto dto, DeviceDbContext db) =>
{
    try
    {
        var newCharger = new Charger(
            dto.Name,
            dto.Code,
            dto.Latitude,
            dto.Longitude,
            dto.Address ?? string.Empty,
            dto.PowerKw ?? 60,
            dto.ConnectorType ?? "CCS2");

        db.Chargers.Add(newCharger);
        await db.SaveChangesAsync();

        return Results.Created($"/api/devices/{newCharger.Id}", newCharger);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
.WithName("CreateDevice")
.WithOpenApi();

// 5. Cập nhật trạng thái trụ sạc (Admin / Kỹ thuật viên bảo trì)
app.MapPut("/api/devices/{idOrCode}/status", async (string idOrCode, UpdateChargerStatusDto dto, DeviceDbContext db) =>
{
    var isGuid = Guid.TryParse(idOrCode, out var guid);
    var charger = await db.Chargers.FirstOrDefaultAsync(c =>
        (isGuid && c.Id == guid) || c.Code == idOrCode);

    if (charger is null)
        return Results.NotFound(new { Message = $"Không tìm thấy trụ sạc '{idOrCode}'." });

    try
    {
        charger.SetStatus(dto.Status);
        await db.SaveChangesAsync();
        return Results.Ok(charger);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { Message = ex.Message });
    }
})
.WithName("UpdateDeviceStatus")
.WithOpenApi();

// 6. Xóa trụ sạc (Admin)
app.MapDelete("/api/devices/{id:guid}", async (Guid id, DeviceDbContext db) =>
{
    var charger = await db.Chargers.FindAsync(id);
    if (charger is null)
        return Results.NotFound(new { Message = $"Không tìm thấy trụ sạc ID '{id}'." });

    db.Chargers.Remove(charger);
    await db.SaveChangesAsync();
    return Results.NoContent();
})
.WithName("DeleteDevice")
.WithOpenApi();

app.Run();

// ==========================================
// DTO ĐẦU VÀO CHO DEVICEMANAGEMENT.API
// ==========================================
public record CreateChargerDto(
    string Name,
    string? Code,
    double Latitude,
    double Longitude,
    string? Address,
    double? PowerKw,
    string? ConnectorType);

public record UpdateChargerStatusDto(string Status);

public partial class Program { }
