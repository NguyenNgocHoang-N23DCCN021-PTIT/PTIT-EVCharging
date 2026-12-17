using DeviceManagement.API.Models;
using DeviceManagement.API.Services;
using Xunit;

namespace EVCharging.Tests;

/// <summary>
/// Bộ kiểm thử đơn vị cho DeviceManagement.API: Domain Model Charger và thuật toán khoảng cách địa lý Haversine.
/// </summary>
public class DeviceManagementTests
{
    [Fact]
    public void Charger_ShouldValidateCoordinatesAndStatusTransitions()
    {
        var charger = new Charger("Trụ Royal City", "VF_RC_01", 21.0031, 105.8152, "72A Nguyễn Trãi", 150, "CCS2");

        Assert.Equal("Available", charger.Status);
        Assert.Equal("VF_RC_01", charger.Code);

        charger.SetStatus("charging");
        Assert.Equal("Charging", charger.Status);

        Assert.Throws<ArgumentException>(() => charger.SetStatus("InvalidStatus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Charger("Bad Lat", "C1", 95.0, 105.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Charger("Bad Power", "C2", 21.0, 105.0, "", -10));
    }

    [Fact]
    public void GeoDistanceCalculator_ShouldCalculateAccurateHaversineDistances()
    {
        // Cùng một vị trí -> khoảng cách bằng 0 km
        Assert.Equal(0, GeoDistanceCalculator.CalculateDistanceKm(21.0031, 105.8152, 21.0031, 105.8152));

        // Royal City (21.0031, 105.8152) -> Vincom Bà Triệu (21.0114, 105.8495) khoảng ~3.68 km (trong bán kính 5 km)
        var royalToBaTrieu = GeoDistanceCalculator.CalculateDistanceKm(21.0031, 105.8152, 21.0114, 105.8495);
        Assert.InRange(royalToBaTrieu, 3.0, 4.5);

        // Royal City Hà Nội -> Landmark 81 TP.HCM (10.7950, 106.7218) phải lớn hơn 1100 km
        var hanoiToHcmc = GeoDistanceCalculator.CalculateDistanceKm(21.0031, 105.8152, 10.7950, 106.7218);
        Assert.True(hanoiToHcmc > 1100);
    }
}
