using System.Text.Json;
using Microsoft.Extensions.Options;
using Notification.API.Options;
using Notification.API.Services;
using Ocpp.Gateway.Services;
using Xunit;

namespace EVCharging.Tests;

/// <summary>
/// Bộ kiểm thử đơn vị cho Ocpp.Gateway (OCPP 1.6-J JSON-RPC) và Notification.API (NotificationStore).
/// </summary>
public class OcppAndNotificationTests
{
    [Fact]
    public void OcppMessageProcessor_BootNotification_ShouldReturnAcceptedAndTriggerEvent()
    {
        var frame = """[2, "msg-001", "BootNotification", {"chargePointVendor":"VinFast","chargePointModel":"VF-DC150"}]""";

        var result = OcppMessageProcessor.ProcessIncomingFrame("VINFAST_HN_01", frame);

        Assert.Equal("BootNotification", result.Action);
        Assert.True(result.ShouldPublishConnectedEvent);

        using var doc = JsonDocument.Parse(result.ResponseFrame);
        Assert.Equal(3, doc.RootElement[0].GetInt32()); // CallResult
        Assert.Equal("msg-001", doc.RootElement[1].GetString());
        Assert.Equal("Accepted", doc.RootElement[2].GetProperty("status").GetString());
    }

    [Fact]
    public void OcppMessageProcessor_HeartbeatAndUnknownAction_ShouldRespondPerSpec()
    {
        var heartbeat = OcppMessageProcessor.ProcessIncomingFrame("CHG_01", """[2, "hb-99", "Heartbeat", {}]""");
        Assert.Equal("Heartbeat", heartbeat.Action);
        Assert.False(heartbeat.ShouldPublishConnectedEvent);
        Assert.Contains("currentTime", heartbeat.ResponseFrame);

        var unknown = OcppMessageProcessor.ProcessIncomingFrame("CHG_01", """[2, "u-1", "UnsupportedAction", {}]""");
        using var errDoc = JsonDocument.Parse(unknown.ResponseFrame);
        Assert.Equal(4, errDoc.RootElement[0].GetInt32()); // CallError
        Assert.Equal("NotImplemented", errDoc.RootElement[2].GetString());
    }

    [Fact]
    public void OcppMessageProcessor_BuildSetChargingProfile_ShouldConvertKwToWatts()
    {
        var frame = OcppMessageProcessor.BuildSetChargingProfileFrame(75.5);

        using var doc = JsonDocument.Parse(frame);
        Assert.Equal(2, doc.RootElement[0].GetInt32());
        Assert.Equal("SetChargingProfile", doc.RootElement[2].GetString());
        var limitWatts = doc.RootElement[3]
            .GetProperty("csChargingProfiles")
            .GetProperty("chargingSchedule")
            .GetProperty("chargingSchedulePeriod")[0]
            .GetProperty("limit")
            .GetDouble();
        Assert.Equal(75500, limitWatts);
    }

    [Fact]
    public void NotificationStore_ShouldStoreFilterAndBoundHistorySize()
    {
        var store = new NotificationStore(Options.Create(new NotificationOptions { MaxHistoryItems = 10 }));

        for (int i = 1; i <= 15; i++)
        {
            store.Add(i % 2 == 0 ? "user-A" : "user-B", "Push", "Billing", $"Title {i}", $"Msg {i}");
        }

        // Chỉ giữ tối đa 10 thông báo mới nhất (chống tràn RAM)
        var recent = store.GetRecent(50);
        Assert.Equal(10, recent.Count);

        var userANotifs = store.GetByRecipient("user-A");
        Assert.All(userANotifs, n => Assert.Equal("user-A", n.RecipientId));
    }
}
