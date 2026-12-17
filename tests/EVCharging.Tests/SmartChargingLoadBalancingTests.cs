using Microsoft.Extensions.Options;
using SmartCharging.API.Options;
using SmartCharging.API.Services;
using Xunit;

namespace EVCharging.Tests;

/// <summary>
/// Bộ kiểm thử đơn vị cho SmartCharging.API: Thuật toán cân bằng tải lưới điện động (Equal-Share Dynamic Load Balancing).
/// </summary>
public class SmartChargingLoadBalancingTests
{
    private static LoadBalancingEngine CreateEngine(double maxStation = 300, double maxCharger = 150, double minCharger = 11)
    {
        var opts = Options.Create(new SmartChargingOptions
        {
            MaxStationPowerKw = maxStation,
            MaxChargerPowerKw = maxCharger,
            MinChargerPowerKw = minCharger
        });
        return new LoadBalancingEngine(opts);
    }

    [Fact]
    public void LoadBalancingEngine_ShouldScalePowerFairlyAsVehiclesJoinAndLeave()
    {
        var engine = CreateEngine(maxStation: 300, maxCharger: 150, minCharger: 11);

        // 1 xe sạc -> giới hạn bởi phần cứng trụ 150 kW (không vượt quá 150 dù trạm có 300 kW)
        var step1 = engine.RegisterChargerAndRebalance("CHG_01");
        Assert.Single(step1);
        Assert.Equal(150.0, step1[0].AllocatedPowerKw);

        // 2 xe sạc -> mỗi xe vẫn được 150 kW (300 / 2 = 150)
        var step2 = engine.RegisterChargerAndRebalance("CHG_02");
        Assert.Equal(2, step2.Count);
        Assert.All(step2, a => Assert.Equal(150.0, a.AllocatedPowerKw));

        // 4 xe sạc -> tự động giảm xuống 75 kW/xe để chống quá tải máy biến áp 300 kW
        engine.RegisterChargerAndRebalance("CHG_03");
        var step4 = engine.RegisterChargerAndRebalance("CHG_04");
        Assert.Equal(4, step4.Count);
        Assert.All(step4, a => Assert.Equal(75.0, a.AllocatedPowerKw));

        // Khi 2 xe rút sạc -> 2 xe còn lại được cấp lại 150 kW/xe
        engine.UnregisterChargerAndRebalance("CHG_03");
        var afterLeave = engine.UnregisterChargerAndRebalance("CHG_04");
        Assert.Equal(2, afterLeave.Count);
        Assert.All(afterLeave, a => Assert.Equal(150.0, a.AllocatedPowerKw));
    }

    [Fact]
    public void LoadBalancingEngine_ShouldClampToMinimumPowerAndSupportGridCapUpdate()
    {
        var engine = CreateEngine(maxStation: 100, maxCharger: 150, minCharger: 11);

        // 20 xe cùng sạc trên trạm 100 kW (100/20 = 5 kW < 11 kW) -> giữ ở ngưỡng sàn 11 kW
        IReadOnlyList<PowerAllocationResult> results = Array.Empty<PowerAllocationResult>();
        for (int i = 1; i <= 20; i++)
        {
            results = engine.RegisterChargerAndRebalance($"CHG_{i:D2}");
        }
        Assert.All(results, a => Assert.Equal(11.0, a.AllocatedPowerKw));

        // Cập nhật giới hạn lưới điện lên 600 kW -> mỗi xe trong 20 xe được 30 kW
        var updated = engine.UpdateStationGridLimit(600);
        Assert.All(updated, a => Assert.Equal(30.0, a.AllocatedPowerKw));

        Assert.Throws<ArgumentOutOfRangeException>(() => engine.UpdateStationGridLimit(0));
    }
}
