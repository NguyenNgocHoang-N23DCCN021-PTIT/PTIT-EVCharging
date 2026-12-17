using Microsoft.Extensions.Options;
using SmartCharging.API.Options;

namespace SmartCharging.API.Services;

/// <summary>
/// Động cơ Cân bằng tải Điện năng Động (Dynamic Load Balancing Engine - Equal-Share Strategy).
/// Khi nhiều xe cắm sạc cùng lúc, thuật toán tự động chia đều công suất trạm biến áp
/// nhằm bảo vệ lưới điện không bị quá tải (sập aptomat), đồng thời tối ưu tốc độ sạc.
/// </summary>
public class LoadBalancingEngine
{
    private readonly object _syncLock = new();
    private readonly Dictionary<string, double> _activeAllocations = new(StringComparer.OrdinalIgnoreCase);

    private double _maxStationPowerKw;
    private readonly double _maxChargerPowerKw;
    private readonly double _minChargerPowerKw;

    public LoadBalancingEngine(IOptions<SmartChargingOptions> options)
    {
        var cfg = options.Value;
        _maxStationPowerKw = cfg.MaxStationPowerKw;
        _maxChargerPowerKw = cfg.MaxChargerPowerKw;
        _minChargerPowerKw = cfg.MinChargerPowerKw;
    }

    /// <summary>
    /// Ghi nhận thêm một trụ đang sạc và tính toán lại phân bổ công suất cho toàn bộ các trụ đang hoạt động.
    /// </summary>
    public IReadOnlyList<PowerAllocationResult> RegisterChargerAndRebalance(string chargerId)
    {
        lock (_syncLock)
        {
            _activeAllocations[chargerId] = 0;
            return RecalculateUnsafe();
        }
    }

    /// <summary>
    /// Gỡ bỏ trụ đã sạc xong và phân bổ lại công suất vừa giải phóng cho các xe còn lại.
    /// </summary>
    public IReadOnlyList<PowerAllocationResult> UnregisterChargerAndRebalance(string chargerId)
    {
        lock (_syncLock)
        {
            _activeAllocations.Remove(chargerId);
            return RecalculateUnsafe();
        }
    }

    /// <summary>
    /// Cập nhật giới hạn công suất lưới điện toàn trạm (ví dụ giờ cao điểm điện lực giảm tải) và cân bằng lại ngay.
    /// </summary>
    public IReadOnlyList<PowerAllocationResult> UpdateStationGridLimit(double newMaxStationPowerKw)
    {
        if (newMaxStationPowerKw <= 0)
            throw new ArgumentOutOfRangeException(nameof(newMaxStationPowerKw), "Công suất giới hạn toàn trạm phải lớn hơn 0 kW.");

        lock (_syncLock)
        {
            _maxStationPowerKw = newMaxStationPowerKw;
            return RecalculateUnsafe();
        }
    }

    /// <summary>
    /// Chủ động tính toán lại toàn bộ bảng phân bổ hiện tại.
    /// </summary>
    public IReadOnlyList<PowerAllocationResult> Rebalance()
    {
        lock (_syncLock)
        {
            return RecalculateUnsafe();
        }
    }

    /// <summary>
    /// Lấy bức tranh tổng quan trạng thái tải điện của trạm tại thời điểm hiện tại.
    /// </summary>
    public GridLoadSnapshot GetSnapshot()
    {
        lock (_syncLock)
        {
            var allocations = _activeAllocations
                .Select(kv => new PowerAllocationResult(kv.Key, kv.Value, _activeAllocations.Count, _maxStationPowerKw))
                .ToList();

            var totalAllocated = Math.Round(allocations.Sum(a => a.AllocatedPowerKw), 2);
            var utilizationPercent = _maxStationPowerKw > 0
                ? Math.Round((totalAllocated / _maxStationPowerKw) * 100.0, 2)
                : 0;

            return new GridLoadSnapshot(
                _maxStationPowerKw,
                _maxChargerPowerKw,
                _minChargerPowerKw,
                totalAllocated,
                utilizationPercent,
                allocations);
        }
    }

    private List<PowerAllocationResult> RecalculateUnsafe()
    {
        var count = _activeAllocations.Count;
        if (count == 0) return new List<PowerAllocationResult>();

        // Công thức Equal-Share: P_allocated = clamp(P_station / N, P_min, P_charger_max)
        var fairShare = _maxStationPowerKw / count;
        var clampedPower = Math.Min(_maxChargerPowerKw, Math.Max(_minChargerPowerKw, fairShare));
        var allocatedKw = Math.Round(clampedPower, 2);

        var results = new List<PowerAllocationResult>(count);
        foreach (var chargerId in _activeAllocations.Keys.ToList())
        {
            _activeAllocations[chargerId] = allocatedKw;
            results.Add(new PowerAllocationResult(chargerId, allocatedKw, count, _maxStationPowerKw));
        }

        return results;
    }
}

public record PowerAllocationResult(
    string ChargerId,
    double AllocatedPowerKw,
    int ActiveChargersCount,
    double StationGridLimitKw);

public record GridLoadSnapshot(
    double MaxStationPowerKw,
    double MaxChargerPowerKw,
    double MinChargerPowerKw,
    double TotalAllocatedPowerKw,
    double GridUtilizationPercent,
    IReadOnlyList<PowerAllocationResult> ActiveChargers);
