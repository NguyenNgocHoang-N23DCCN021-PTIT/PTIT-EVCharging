namespace SessionManagement.API.Options;

/// <summary>
/// Cấu hình giả lập thông số đo lường (Telemetry) và công suất sạc nạp từ appsettings.json (No Hardcoding).
/// </summary>
public class SimulationOptions
{
    public const string SectionName = "ChargingSimulation";

    // Cho phép bật/tắt tiến trình giả lập qua file cấu hình hoặc biến môi trường
    public bool Enabled { get; set; } = true;

    // Mã trụ sạc mặc định dùng để phát sóng Telemetry mẫu qua SignalR
    public string DefaultSimulatedChargerId { get; set; } = "CHARGER_01";

    // Chu kỳ đẩy dữ liệu Real-time xuống Client (giây)
    public int IntervalSeconds { get; set; } = 5;

    // Điện áp cơ sở và biên độ dao động (Vôn)
    public double BaseVoltage { get; set; } = 395.0;
    public double VoltageVariance { get; set; } = 10.0;

    // Dòng điện cơ sở và biên độ dao động (Ampe)
    public double BaseCurrent { get; set; } = 30.0;
    public double CurrentVariance { get; set; } = 4.0;

    // Lượng điện năng tích lũy mỗi chu kỳ (kWh)
    public double KWhIncrementPerTick { get; set; } = 0.15;

    // Công suất ước tính mặc định (kW) dùng để quy đổi sản lượng điện khi kết thúc phiên
    public double EstimatedPowerKw { get; set; } = 12.5;
}
