using SharedKernel;

namespace DeviceManagement.API.Models;

/// <summary>
/// Thực thể Domain đại diện cho Trụ sạc xe điện (Aggregate Root theo chuẩn DDD).
/// Quản lý định danh, tọa độ địa lý (Vĩ độ / Kinh độ), thông số công suất và vòng đời trạng thái trụ sạc.
/// </summary>
public class Charger : Entity<Guid>, IAggregateRoot
{
    // Tập trạng thái hợp lệ theo vòng đời vận hành trụ sạc thực tế (OCPP)
    public static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Available", "Connected", "Charging", "Faulted", "Offline"
    };

    // Mã trụ sạc thân thiện (ví dụ: VINFAST_HN_01) dùng để liên kết nhanh với Session/OCPP/QR Code
    public string Code { get; private set; } = string.Empty;

    // Tên hiển thị của trạm/trụ sạc
    public string Name { get; private set; } = string.Empty;

    // Trạng thái hiện tại (Available, Connected, Charging, Faulted, Offline)
    public string Status { get; private set; } = "Available";

    // Vĩ độ địa lý (-90 đến 90) phục vụ tìm kiếm bán kính trên bản đồ
    public double Latitude { get; private set; }

    // Kinh độ địa lý (-180 đến 180) phục vụ tìm kiếm bán kính trên bản đồ
    public double Longitude { get; private set; }

    // Địa chỉ thực tế của trạm sạc
    public string Address { get; private set; } = string.Empty;

    // Công suất tối đa của trụ sạc (kW), ví dụ: 60kW, 150kW, 250kW
    public double PowerKw { get; private set; } = 60;

    // Chuẩn cổng sạc (CCS2, Type2, CHAdeMO)
    public string ConnectorType { get; private set; } = "CCS2";

    // Thời điểm cập nhật trạng thái gần nhất theo giờ UTC
    public DateTime LastUpdatedAt { get; private set; } = DateTime.UtcNow;

    // Constructor đầy đủ dùng khi quản trị viên đăng ký trụ sạc mới
    public Charger(
        string name,
        string? code = null,
        double latitude = 0,
        double longitude = 0,
        string address = "",
        double powerKw = 60,
        string connectorType = "CCS2")
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tên trụ sạc không được để trống.", nameof(name));

        ValidateCoordinates(latitude, longitude);
        if (powerKw <= 0)
            throw new ArgumentOutOfRangeException(nameof(powerKw), "Công suất trụ sạc phải lớn hơn 0 kW.");

        Id = Guid.NewGuid();
        Code = string.IsNullOrWhiteSpace(code) ? $"CHG_{Id.ToString("N")[..8].ToUpperInvariant()}" : code.Trim();
        Name = name.Trim();
        Status = "Available";
        Latitude = latitude;
        Longitude = longitude;
        Address = address.Trim();
        PowerKw = powerKw;
        ConnectorType = string.IsNullOrWhiteSpace(connectorType) ? "CCS2" : connectorType.Trim();
        LastUpdatedAt = DateTime.UtcNow;
    }

    // Constructor dùng khi nhận sự kiện kết nối lần đầu từ OCPP Gateway
    public Charger(Guid id, string name)
    {
        Id = id;
        Code = $"OCPP_{id.ToString("N")[..8].ToUpperInvariant()}";
        Name = string.IsNullOrWhiteSpace(name) ? Code : name.Trim();
        Status = "Connected";
        PowerKw = 60;
        ConnectorType = "CCS2";
        LastUpdatedAt = DateTime.UtcNow;
    }

    // Constructor rỗng dành riêng cho Entity Framework Core nạp dữ liệu từ PostgreSQL
    protected Charger() { }

    // Đóng gói nghiệp vụ thay đổi trạng thái (DDD Encapsulation)
    public void SetStatus(string newStatus)
    {
        if (string.IsNullOrWhiteSpace(newStatus) || !AllowedStatuses.Contains(newStatus.Trim()))
        {
            throw new ArgumentException(
                $"Trạng thái '{newStatus}' không hợp lệ. Các trạng thái hỗ trợ: {string.Join(", ", AllowedStatuses)}.",
                nameof(newStatus));
        }

        Status = AllowedStatuses.First(s => s.Equals(newStatus.Trim(), StringComparison.OrdinalIgnoreCase));
        LastUpdatedAt = DateTime.UtcNow;
    }

    // Cập nhật tọa độ vị trí địa lý của trạm sạc
    public void UpdateLocation(double latitude, double longitude, string address)
    {
        ValidateCoordinates(latitude, longitude);
        Latitude = latitude;
        Longitude = longitude;
        Address = address.Trim();
        LastUpdatedAt = DateTime.UtcNow;
    }

    private static void ValidateCoordinates(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude), "Vĩ độ phải nằm trong khoảng [-90, 90].");
        if (longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude), "Kinh độ phải nằm trong khoảng [-180, 180].");
    }
}
