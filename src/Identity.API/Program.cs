using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EventBus.Abstractions;
using EventBusRabbitMQ;
using Identity.API.Infrastructure;
using Identity.API.Models;
using Identity.API.Services;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SharedKernel.Events;

var builder = WebApplication.CreateBuilder(args);

// 1. Bật cấu hình mặc định SOA (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// 2. KẾT NỐI CƠ SỞ DỮ LIỆU POSTGRESQL ĐỘC LẬP (Database-per-Service)
builder.AddNpgsqlDbContext<IdentityDbContext>("identity-db");

// 3. KẾT NỐI RABBITMQ ĐỂ PHÁT SỰ KIỆN USER REGISTERED SANG BILLING & NOTIFICATION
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

// 4. ĐĂNG KÝ DỊCH VỤ SINH JWT TOKEN VÀO DI CONTAINER
builder.Services.AddScoped<ITokenService, JwtTokenService>();

// 5. CẤU HÌNH XÁC THỰC & PHÂN QUYỀN TẦNG DỊCH VỤ (DEFENSE IN DEPTH)
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"]
    ?? throw new InvalidOperationException("Chưa cấu hình khóa bí mật 'Jwt:Key' trong appsettings.json.");
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = !string.IsNullOrWhiteSpace(jwtIssuer),
            ValidIssuer = jwtIssuer,
            ValidateAudience = !string.IsNullOrWhiteSpace(jwtAudience),
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});

// 6. CẤU HÌNH SWAGGER HỖ TRỢ NHẬP JWT BEARER TOKEN TRỰC TIẾP
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "EV Charging - Identity.API",
        Version = "v1",
        Description = "Dịch vụ Quản lý Danh tính, Phân quyền RBAC và Cấp phát JWT Token."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập chuỗi JWT Token vào đây (không cần gõ chữ Bearer)."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// 7. TỰ ĐỘNG CẬP NHẬT DATABASE VỚI CƠ CHẾ RETRY AN TOÀN KHI POSTGRESQL ĐANG KHỞI ĐỘNG
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    for (int retry = 1; retry <= 10; retry++)
    {
        try
        {
            dbContext.Database.Migrate();
            logger.LogInformation("Database Identity đã áp dụng Migration bảng Users thành công.");
            break;
        }
        catch (Exception ex)
        {
            if (retry == 10)
            {
                logger.LogError(ex, "Không thể kết nối Identity Database sau 10 lần thử.");
                throw;
            }
            logger.LogWarning("PostgreSQL đang khởi tạo ({Message})... Đợi 3s và thử lại lần {Retry}/10", ex.Message, retry);
            Thread.Sleep(3000);
        }
    }
}

// Bật HealthChecks (/health, /alive), CorrelationId và ProblemDetails
app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

// ==========================================
// KHAI BÁO CÁC MINIMAL API XÁC THỰC (RESTful)
// ==========================================
var allowedRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Driver", "Admin" };

// 1. API ĐĂNG KÝ TÀI KHOẢN (POST /api/identity/register)
app.MapPost("/api/identity/register", async (
    RegisterDto dto,
    IdentityDbContext db,
    ITokenService tokenService,
    IEventBus eventBus,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
    {
        return Results.BadRequest(new { Message = "Username, Email và Password không được để trống." });
    }

    if (dto.Password.Length < 6)
    {
        return Results.BadRequest(new { Message = "Mật khẩu phải có tối thiểu 6 ký tự." });
    }

    var existingUser = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username || u.Email == dto.Email);
    if (existingUser != null)
    {
        return Results.Conflict(new { Message = "Tên đăng nhập hoặc Email đã tồn tại trên hệ thống." });
    }

    // Chuẩn hóa vai trò: chỉ chấp nhận Driver hoặc Admin, mặc định là Driver
    var requestedRole = string.IsNullOrWhiteSpace(dto.Role) ? "Driver" : dto.Role.Trim();
    if (!allowedRoles.Contains(requestedRole))
    {
        return Results.BadRequest(new { Message = "Vai trò không hợp lệ. Chỉ chấp nhận 'Driver' hoặc 'Admin'." });
    }
    var normalizedRole = string.Equals(requestedRole, "Admin", StringComparison.OrdinalIgnoreCase) ? "Admin" : "Driver";

    // Băm mật khẩu theo chuẩn PBKDF2-HMAC-SHA256 kèm Salt ngẫu nhiên
    var passwordHash = PasswordHasher.Hash(dto.Password);
    var newUser = new User(dto.Username.Trim(), dto.Email.Trim(), passwordHash, normalizedRole);

    db.Users.Add(newUser);
    await db.SaveChangesAsync();

    // Phát sự kiện bất đồng bộ UserRegisteredEvent để Billing tự động khởi tạo Ví điện tử
    try
    {
        await eventBus.PublishAsync(new UserRegisteredEvent(newUser.Id, newUser.Username, newUser.Email, newUser.Role));
    }
    catch (Exception ex)
    {
        // Đảm bảo tính sẵn sàng cao: nếu RabbitMQ đang gián đoạn tạm thời vẫn trả kết quả đăng ký thành công và ghi log cảnh báo
        logger.LogWarning(ex, "Không thể phát sự kiện UserRegisteredEvent cho tài khoản {Username}", newUser.Username);
    }

    var token = tokenService.GenerateToken(newUser);

    return Results.Created($"/api/identity/users/{newUser.Id}", new
    {
        Message = "Đăng ký tài khoản thành công!",
        UserId = newUser.Id,
        Username = newUser.Username,
        Email = newUser.Email,
        Role = newUser.Role,
        Token = token
    });
})
.WithName("Register")
.WithOpenApi();

// 2. API ĐĂNG NHẬP (POST /api/identity/login)
app.MapPost("/api/identity/login", async (LoginDto dto, IdentityDbContext db, ITokenService tokenService) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username);

    if (user == null || !PasswordHasher.Verify(dto.Password, user.PasswordHash))
    {
        return Results.Unauthorized();
    }

    var token = tokenService.GenerateToken(user);

    return Results.Ok(new
    {
        Message = "Đăng nhập thành công!",
        UserId = user.Id,
        Username = user.Username,
        Email = user.Email,
        Role = user.Role,
        Token = token
    });
})
.WithName("Login")
.WithOpenApi();

// 3. API XEM HỒ SƠ CÁ NHÂN TỪ JWT CLAIMS (GET /api/identity/me)
app.MapGet("/api/identity/me", async (ClaimsPrincipal principal, IdentityDbContext db) =>
{
    var userIdValue = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);

    if (!Guid.TryParse(userIdValue, out var userId))
    {
        return Results.Unauthorized();
    }

    var user = await db.Users
        .Where(u => u.Id == userId)
        .Select(u => new { u.Id, u.Username, u.Email, u.Role })
        .FirstOrDefaultAsync();

    return user is null ? Results.NotFound() : Results.Ok(user);
})
.RequireAuthorization()
.WithName("GetCurrentUser")
.WithOpenApi();

// 4. API LẤY DANH SÁCH NGƯỜI DÙNG (Chỉ dành cho Admin - GET /api/identity/users)
app.MapGet("/api/identity/users", async (IdentityDbContext db) =>
{
    var users = await db.Users.Select(u => new
    {
        u.Id,
        u.Username,
        u.Email,
        u.Role
    }).ToListAsync();

    return Results.Ok(users);
})
.RequireAuthorization("AdminOnly")
.WithName("GetUsers")
.WithOpenApi();

app.Run();

// ==========================================
// ĐỊNH NGHĨA DTO (DATA TRANSFER OBJECTS)
// ==========================================
public record RegisterDto(string Username, string Email, string Password, string? Role = "Driver");
public record LoginDto(string Username, string Password);

public partial class Program { }
