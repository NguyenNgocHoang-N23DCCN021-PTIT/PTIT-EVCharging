// Import các thư viện Entity Framework, Models và Dịch vụ xác thực vừa tạo
using Microsoft.EntityFrameworkCore;
using Identity.API.Models;
using Identity.API.Services;

var builder = WebApplication.CreateBuilder(args);

// Bật bộ phát sóng OpenTelemetry để báo cáo cho Aspire Dashboard
builder.AddServiceDefaults();

// CẤU HÌNH DATABASE POSTGRESQL TỰ ĐỘNG
builder.AddNpgsqlDbContext<Identity.API.Infrastructure.IdentityDbContext>("identity-db");

// ĐĂNG KÝ DI CONTAINER
// Đăng ký dịch vụ cấp phát JWT Token theo nguyên lý DI (Scoped: Vòng đời theo từng HTTP Request)
builder.Services.AddScoped<ITokenService, JwtTokenService>();

// Cấu hình Swagger để test trực tiếp trên Web
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// TỰ ĐỘNG CẬP NHẬT DATABASE VỚI CƠ CHẾ RETRY AN TOÀN (Chờ PostgreSQL khởi tạo xong)
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<Identity.API.Infrastructure.IdentityDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    
    for (int retry = 1; retry <= 10; retry++)
    {
        try
        {
            dbContext.Database.Migrate();
            logger.LogInformation("✅ Database Identity đã Migrate cấu trúc bảng Users thành công!");
            break;
        }
        catch (Exception ex)
        {
            if (retry == 10) throw;
            logger.LogWarning("⏳ PostgreSQL đang khởi tạo... Đợi 3s và thử lại lần {Retry}/10", retry);
            Thread.Sleep(3000);
        }
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// ==========================================
// KHAI BÁO CÁC MINIMAL API XÁC THỰC
// ==========================================

// 1. API ĐĂNG KÝ TÀI KHOẢN (POST /api/identity/register)
app.MapPost("/api/identity/register", async (RegisterDto dto, Identity.API.Infrastructure.IdentityDbContext db, ITokenService tokenService) =>
{
    // Kiểm tra tính hợp lệ của dữ liệu đầu vào
    if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.Password))
    {
        return Results.BadRequest(new { Message = "Username và Password không được để trống." });
    }

    // Kiểm tra xem Username hoặc Email đã có người sử dụng chưa
    var existingUser = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username || u.Email == dto.Email);
    if (existingUser != null)
    {
        return Results.BadRequest(new { Message = "Tên đăng nhập hoặc Email đã tồn tại trên hệ thống." });
    }

    // Băm mật khẩu thành chuỗi mã hóa một chiều
    var passwordHash = PasswordHasher.Hash(dto.Password);

    // Mặc định tài khoản đăng ký mới là tài xế (Driver) nếu không chỉ định
    var role = string.IsNullOrWhiteSpace(dto.Role) ? "Driver" : dto.Role;
    var newUser = new User(dto.Username, dto.Email, passwordHash, role);

    // Lưu vào cơ sở dữ liệu
    db.Users.Add(newUser);
    await db.SaveChangesAsync();

    // Sinh ngay JWT Token để tài xế sử dụng ngay mà không cần bắt đăng nhập lại
    var token = tokenService.GenerateToken(newUser);

    return Results.Created($"/api/users/{newUser.Id}", new 
    {
        Message = "Đăng ký tài khoản thành công!",
        UserId = newUser.Id,
        Username = newUser.Username,
        Role = newUser.Role,
        Token = token
    });
})
.WithName("Register")
.WithOpenApi();

// 2. API ĐĂNG NHẬP (POST /api/identity/login)
app.MapPost("/api/identity/login", async (LoginDto dto, Identity.API.Infrastructure.IdentityDbContext db, ITokenService tokenService) =>
{
    // Tìm tài khoản theo username trong PostgreSQL
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username);
    
    // Nếu không tìm thấy hoặc mật khẩu không khớp mã băm -> Từ chối đăng nhập (Mã 401 Unauthorized)
    if (user == null || !PasswordHasher.Verify(dto.Password, user.PasswordHash))
    {
        return Results.Unauthorized();
    }

    // Sinh thẻ căn cước số (JWT Token) chứa thông tin định danh và phân quyền
    var token = tokenService.GenerateToken(user);

    return Results.Ok(new 
    {
        Message = "Đăng nhập thành công!",
        UserId = user.Id,
        Username = user.Username,
        Role = user.Role,
        Token = token
    });
})
.WithName("Login")
.WithOpenApi();

// 3. API LẤY DANH SÁCH USER (Cho Admin xem danh sách)
app.MapGet("/api/identity/users", async (Identity.API.Infrastructure.IdentityDbContext db) =>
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
.WithName("GetUsers")
.WithOpenApi();

app.Run();

// ==========================================
// ĐỊNH NGHĨA DTO (DATA TRANSFER OBJECTS)
// ==========================================
public record RegisterDto(string Username, string Email, string Password, string? Role);
public record LoginDto(string Username, string Password);
