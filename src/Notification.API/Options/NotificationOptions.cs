namespace Notification.API.Options;

/// <summary>
/// Cấu hình dịch vụ Thông báo được nạp từ appsettings.json (No Hardcoding).
/// </summary>
public class NotificationOptions
{
    public const string SectionName = "Notification";

    // Độ trễ giả lập khi gọi API bên thứ 3 (Firebase / Zalo ZNS / Email SMTP) tính bằng mili-giây
    public int SimulatedDispatchDelayMs { get; set; } = 150;

    // Số lượng thông báo tối đa lưu trong bộ nhớ đệm lịch sử để tra cứu qua REST API
    public int MaxHistoryItems { get; set; } = 200;
}
