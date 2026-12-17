using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using ApiGateway.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);

// 1. Nhúng cấu hình mặc định SOA của Aspire (OpenTelemetry, HealthChecks, ProblemDetails, CorrelationId)
builder.AddServiceDefaults();

// Nạp cấu hình danh sách Swagger của các Microservice cho Unified API Portal
builder.Services.Configure<SwaggerPortalOptions>(
    builder.Configuration.GetSection(SwaggerPortalOptions.SectionName));

// 2. CẤU HÌNH XÁC THỰC JWT BEARER TẠI CỔNG BIÊN (EDGE AUTHENTICATION)
// Đọc khóa bí mật và thông số phát hành từ appsettings.json / biến môi trường (Tuân thủ No hardcoding)
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"]
    ?? throw new InvalidOperationException("Chưa cấu hình khóa bí mật 'Jwt:Key' cho ApiGateway.");
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            // Kiểm tra chữ ký số, đơn vị phát hành (Issuer), đối tượng (Audience) và hạn sử dụng
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = !string.IsNullOrWhiteSpace(jwtIssuer),
            ValidIssuer = jwtIssuer,
            ValidateAudience = !string.IsNullOrWhiteSpace(jwtAudience),
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            // Giảm sai số đồng hồ về 30 giây để phát hiện token hết hạn sát thực tế
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Hỗ trợ truyền JWT Token qua Query String (?access_token=...) khi kết nối SignalR WebSockets
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/charging"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

// 3. CẤU HÌNH PHÂN QUYỀN THEO VAI TRÒ (RBAC POLICIES) CHO CÁC YARP ROUTES
builder.Services.AddAuthorization(options =>
{
    // Chính sách yêu cầu đã đăng nhập hợp lệ (bất kỳ vai trò nào)
    options.AddPolicy("AuthenticatedUser", policy =>
        policy.RequireAuthenticatedUser());

    // Chính sách cho phép Tài xế (Driver) hoặc Quản trị viên (Admin)
    options.AddPolicy("DriverOrAdmin", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole("Driver", "Admin"));

    // Chính sách chỉ dành riêng cho Quản trị viên vận hành hệ thống (Admin)
    options.AddPolicy("AdminOnly", policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole("Admin"));
});

// 4. CẤU HÌNH GIỚI HẠN LƯU LƯỢNG (RATE LIMITING) CHỐNG QUÁ TẢI / DDoS
var rateLimitSection = builder.Configuration.GetSection("RateLimiting");
var permitLimit = rateLimitSection.GetValue<int>("PermitLimit", 100);
var windowSeconds = rateLimitSection.GetValue<int>("WindowSeconds", 60);
var queueLimit = rateLimitSection.GetValue<int>("QueueLimit", 10);

builder.Services.AddRateLimiter(options =>
{
    // Trả về mã chuẩn HTTP 429 Too Many Requests khi vượt ngưỡng
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("fixed", limiterOptions =>
    {
        limiterOptions.PermitLimit = permitLimit;
        limiterOptions.Window = TimeSpan.FromSeconds(windowSeconds);
        limiterOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit = queueLimit;
    });
});

// 5. CẤU HÌNH CORS PHỤC VỤ TÁCH BIỆT FRONTEND (WEB ADMIN / MOBILE CLIENT)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        }
    });
});

// 6. KÍCH HOẠT YARP REVERSE PROXY + ASPIRE SERVICE DISCOVERY + CHUYỂN TIẾP IDENTITY HEADERS
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(transformBuilderContext =>
    {
        // Chống giả mạo: Xóa sạch các header định danh nội bộ do Client tự gửi lên,
        // sau đó chỉ gắn lại từ Claims đã được Gateway xác thực chữ ký JWT thành công.
        transformBuilderContext.AddRequestTransform(transformContext =>
        {
            transformContext.ProxyRequest.Headers.Remove("X-User-Id");
            transformContext.ProxyRequest.Headers.Remove("X-User-Name");
            transformContext.ProxyRequest.Headers.Remove("X-User-Role");

            var user = transformContext.HttpContext.User;
            if (user.Identity?.IsAuthenticated == true)
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)
                             ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
                var userName = user.FindFirstValue(JwtRegisteredClaimNames.Name)
                               ?? user.Identity.Name;
                var userRole = user.FindFirstValue(ClaimTypes.Role);

                if (!string.IsNullOrWhiteSpace(userId))
                    transformContext.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Id", userId);

                if (!string.IsNullOrWhiteSpace(userName))
                    transformContext.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Name", userName);

                if (!string.IsNullOrWhiteSpace(userRole))
                    transformContext.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Role", userRole);
            }

            return ValueTask.CompletedTask;
        });
    });

var app = builder.Build();

// 7. THỨ TỰ PIPELINE MIDDLEWARE CHUẨN ASP.NET CORE
// HealthChecks (/health, /alive), CorrelationId và ProblemDetails Exception Handler
app.MapDefaultEndpoints();

// Bật trang Swagger UI hợp nhất (Unified API Portal) cho toàn bộ Microservices ở môi trường Development
if (app.Environment.IsDevelopment())
{
    var swaggerPortal = app.Services.GetRequiredService<IOptions<SwaggerPortalOptions>>().Value;
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.DocumentTitle = swaggerPortal.DocumentTitle;
        // Giữ nguyên JWT Token khi người dùng chuyển đổi giữa các Microservice trong dropdown
        options.EnablePersistAuthorization();
        options.DisplayRequestDuration();

        foreach (var service in swaggerPortal.Services)
        {
            options.SwaggerEndpoint(service.Url, service.Name);
        }
    });

    // Tự động chuyển hướng đường dẫn gốc "/" vào trang tra cứu API "/swagger"
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

// Bật CORS trước Authentication/RateLimiter
app.UseCors();

// Bật giới hạn lưu lượng (Rate Limiting)
app.UseRateLimiter();

// Bật xác thực JWT (đọc và kiểm tra chữ ký Bearer Token)
app.UseAuthentication();

// Bật kiểm tra chính sách phân quyền (DriverOrAdmin / AdminOnly)
app.UseAuthorization();

// Áp dụng bộ định tuyến ngược YARP
app.MapReverseProxy();

app.Run();

// Khai báo partial Program để hỗ trợ kiểm thử tích hợp (Integration Tests) nếu cần
public partial class Program { }
