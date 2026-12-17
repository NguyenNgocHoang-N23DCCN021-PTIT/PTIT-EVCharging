namespace DeviceManagement.API.Options;

/// <summary>
/// Cấu hình tìm kiếm địa lý và danh sách trạm sạc khởi tạo mẫu được nạp từ appsettings.json (No Hardcoding).
/// </summary>
public class DeviceCatalogOptions
{
    public const string SectionName = "DeviceCatalog";

    // Bán kính tìm kiếm mặc định (km) nếu Client không truyền tham số radiusKm
    public double DefaultSearchRadiusKm { get; set; } = 5.0;

    // Danh sách trạm sạc khởi tạo khi Database trống (dùng cho môi trường Development/Demo)
    public List<SeedChargerOption> SeedChargers { get; set; } = new();
}

public class SeedChargerOption
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Address { get; set; } = string.Empty;
    public double PowerKw { get; set; } = 60;
    public string ConnectorType { get; set; } = "CCS2";
}
