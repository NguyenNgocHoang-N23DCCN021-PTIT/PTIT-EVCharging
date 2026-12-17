namespace ApiGateway.Options;

/// <summary>
/// Cấu hình danh sách tài liệu OpenAPI (Swagger) của các Microservices hiển thị tại Unified API Portal.
/// Đọc từ appsettings.json (No Hardcoding).
/// </summary>
public class SwaggerPortalOptions
{
    public const string SectionName = "SwaggerPortal";

    // Tiêu đề hiển thị trên thanh trình duyệt của trang Swagger hợp nhất
    public string DocumentTitle { get; set; } = "EV Charging System - Unified SOA API Portal";

    // Danh sách endpoint OpenAPI của từng Microservice được Gateway gom lại
    public List<SwaggerServiceItem> Services { get; set; } = new();
}

public class SwaggerServiceItem
{
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}
