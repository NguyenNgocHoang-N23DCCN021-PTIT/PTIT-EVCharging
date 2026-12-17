using EventBus.Events;

namespace SharedKernel.Events;

/// <summary>
/// Sự kiện tích hợp (Integration Event) phát ra khi người dùng mới đăng ký tài khoản tại Identity.API.
/// Luồng SOA bất đồng bộ: Identity.API -> RabbitMQ -> Billing.API (tự động tạo Ví điện tử) & Notification.API (gửi lời chào).
/// </summary>
public record UserRegisteredEvent : IntegrationEvent
{
    // Mã định danh duy nhất của người dùng vừa đăng ký
    public Guid UserId { get; init; }

    // Tên đăng nhập của tài khoản
    public string Username { get; init; } = string.Empty;

    // Email dùng để gửi hóa đơn và thông báo
    public string Email { get; init; } = string.Empty;

    // Vai trò phân quyền (Driver / Admin)
    public string Role { get; init; } = "Driver";

    // Constructor mặc định hỗ trợ bộ giải tuần tự (Deserializer) của MassTransit/JSON
    public UserRegisteredEvent() : base() { }

    // Constructor nghiệp vụ khởi tạo sự kiện khi đăng ký thành công
    public UserRegisteredEvent(Guid userId, string username, string email, string role) : base()
    {
        UserId = userId;
        Username = username;
        Email = email;
        Role = role;
    }
}
