using System.Text.Json;

namespace Ocpp.Gateway.Services;

/// <summary>
/// Kết quả xử lý một khung tin OCPP 1.6-J JSON-RPC từ trụ sạc vật lý.
/// </summary>
public record OcppProcessResult(
    string ResponseFrame,
    string Action,
    bool ShouldPublishConnectedEvent);

/// <summary>
/// Bộ phân tích và xử lý giao thức quốc tế OCPP 1.6-J (Open Charge Point Protocol over JSON WebSockets).
/// Chuẩn khung tin OCPP:
/// - Call (Yêu cầu từ trụ):      [2, "&lt;UniqueId&gt;", "&lt;Action&gt;", { ...payload }]
/// - CallResult (Phản hồi OK):   [3, "&lt;UniqueId&gt;", { ...payload }]
/// - CallError (Phản hồi lỗi):   [4, "&lt;UniqueId&gt;", "&lt;ErrorCode&gt;", "&lt;Description&gt;", {}]
/// </summary>
public static class OcppMessageProcessor
{
    public const int MessageTypeCall = 2;
    public const int MessageTypeCallResult = 3;
    public const int MessageTypeCallError = 4;

    public static OcppProcessResult ProcessIncomingFrame(string chargerId, string rawJsonFrame, int heartbeatIntervalSeconds = 60)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJsonFrame);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 3)
            {
                return new OcppProcessResult(
                    BuildCallError("0", "FormatViolation", "Khung tin OCPP 1.6-J phải là mảng JSON tối thiểu 3 phần tử."),
                    "Invalid",
                    false);
            }

            var messageType = root[0].GetInt32();
            var uniqueId = root[1].GetString() ?? Guid.NewGuid().ToString("N");

            if (messageType != MessageTypeCall)
            {
                return new OcppProcessResult(
                    BuildCallError(uniqueId, "ProtocolError", "Gateway chỉ tiếp nhận khung tin OCPP Call (MessageType = 2) từ trụ sạc."),
                    "UnsupportedType",
                    false);
            }

            var action = root[2].GetString() ?? string.Empty;
            var nowIso = DateTime.UtcNow.ToString("O");

            return action switch
            {
                // Trụ sạc khởi động và đăng ký vào hệ thống trung tâm
                "BootNotification" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new { status = "Accepted", currentTime = nowIso, interval = heartbeatIntervalSeconds }),
                    action,
                    true),

                // Trụ sạc gửi nhịp tim định kỳ xác nhận còn trực tuyến
                "Heartbeat" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new { currentTime = nowIso }),
                    action,
                    false),

                // Trụ sạc báo thay đổi trạng thái phần cứng (Available / Charging / Faulted)
                "StatusNotification" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new { }),
                    action,
                    false),

                // Trụ sạc gửi thông số công tơ điện định kỳ (Volt, Ampe, Wh)
                "MeterValues" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new { }),
                    action,
                    false),

                // Trụ sạc xác nhận bắt đầu giao dịch sạc
                "StartTransaction" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new
                    {
                        transactionId = Random.Shared.Next(100000, 999999),
                        idTagInfo = new { status = "Accepted" }
                    }),
                    action,
                    false),

                // Trụ sạc xác nhận kết thúc giao dịch sạc
                "StopTransaction" => new OcppProcessResult(
                    BuildCallResult(uniqueId, new { idTagInfo = new { status = "Accepted" } }),
                    action,
                    false),

                _ => new OcppProcessResult(
                    BuildCallError(uniqueId, "NotImplemented", $"Hành động OCPP '{action}' chưa được hỗ trợ trên trạm '{chargerId}'."),
                    action,
                    false)
            };
        }
        catch (JsonException)
        {
            return new OcppProcessResult(
                BuildCallError("0", "FormationViolation", "Chuỗi JSON không hợp lệ theo chuẩn OCPP 1.6-J."),
                "InvalidJson",
                false);
        }
    }

    /// <summary>
    /// Đóng gói lệnh SetChargingProfile theo chuẩn OCPP 1.6-J để gửi xuống trụ sạc khi SmartCharging thay đổi giới hạn kW.
    /// </summary>
    public static string BuildSetChargingProfileFrame(double allocatedPowerKw)
    {
        var uniqueId = Guid.NewGuid().ToString("N")[..12];
        var payload = new
        {
            connectorId = 1,
            csChargingProfiles = new
            {
                chargingProfileId = 1,
                stackLevel = 0,
                chargingProfilePurpose = "TxDefaultProfile",
                chargingProfileKind = "Absolute",
                chargingSchedule = new
                {
                    chargingRateUnit = "W",
                    chargingSchedulePeriod = new[]
                    {
                        new { startPeriod = 0, limit = Math.Round(allocatedPowerKw * 1000.0, 0) }
                    }
                }
            }
        };

        return JsonSerializer.Serialize(new object[] { MessageTypeCall, uniqueId, "SetChargingProfile", payload });
    }

    private static string BuildCallResult(string uniqueId, object payload)
        => JsonSerializer.Serialize(new object[] { MessageTypeCallResult, uniqueId, payload });

    private static string BuildCallError(string uniqueId, string errorCode, string description)
        => JsonSerializer.Serialize(new object[] { MessageTypeCallError, uniqueId, errorCode, description, new { } });
}
