namespace DeviceManagement.API.Services;

/// <summary>
/// Dịch vụ tính toán khoảng cách địa lý theo công thức Haversine trên bề mặt cầu Trái Đất.
/// Cho phép tìm chính xác các trạm sạc trong bán kính N km quanh vị trí GPS của tài xế.
/// </summary>
public static class GeoDistanceCalculator
{
    // Bán kính trung bình Trái Đất tính theo kilômét
    private const double EarthRadiusKm = 6371.0;

    /// <summary>
    /// Tính khoảng cách đường chim bay (km) giữa 2 tọa độ GPS (Vĩ độ, Kinh độ).
    /// </summary>
    public static double CalculateDistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLon = DegreesToRadians(lon2 - lon1);

        var radLat1 = DegreesToRadians(lat1);
        var radLat2 = DegreesToRadians(lat2);

        // Công thức Haversine: a = sin²(Δφ/2) + cos(φ1)·cos(φ2)·sin²(Δλ/2)
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(radLat1) * Math.Cos(radLat2)
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return Math.Round(EarthRadiusKm * c, 3);
    }

    private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
