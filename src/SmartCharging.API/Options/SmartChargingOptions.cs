namespace SmartCharging.API.Options;

/// <summary>
/// Cấu hình giới hạn công suất lưới điện của trạm sạc được nạp từ appsettings.json (No Hardcoding).
/// </summary>
public class SmartChargingOptions
{
    public const string SectionName = "SmartCharging";

    // Tổng công suất tối đa của máy biến áp toàn trạm (kW)
    public double MaxStationPowerKw { get; set; } = 300.0;

    // Công suất tối đa phần cứng của từng trụ sạc đơn lẻ (kW)
    public double MaxChargerPowerKw { get; set; } = 150.0;

    // Công suất sàn tối thiểu duy trì phiên sạc ổn định (kW)
    public double MinChargerPowerKw { get; set; } = 11.0;
}
