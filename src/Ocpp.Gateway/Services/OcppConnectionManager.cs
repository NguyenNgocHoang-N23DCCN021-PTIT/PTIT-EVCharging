using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace Ocpp.Gateway.Services;

/// <summary>
/// Quản lý tập trung các kết nối WebSocket sống tới bảng mạch trụ sạc vật lý (OCPP 1.6-J).
/// Cho phép hệ thống trung tâm chủ động đẩy lệnh điều khiển (ví dụ SetChargingProfile) xuống đúng trụ sạc.
/// </summary>
public class OcppConnectionManager
{
    private readonly ConcurrentDictionary<string, WebSocket> _sockets = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string chargerId, WebSocket socket)
    {
        _sockets[chargerId] = socket;
    }

    public void Unregister(string chargerId)
    {
        _sockets.TryRemove(chargerId, out _);
    }

    public IReadOnlyCollection<string> GetConnectedChargers()
        => _sockets.Where(kv => kv.Value.State == WebSocketState.Open).Select(kv => kv.Key).ToList();

    /// <summary>
    /// Gửi một khung tin OCPP JSON-RPC xuống trụ sạc đang kết nối WebSocket.
    /// </summary>
    public async Task<bool> SendFrameAsync(string chargerId, string jsonFrame, CancellationToken cancellationToken = default)
    {
        if (!_sockets.TryGetValue(chargerId, out var socket) || socket.State != WebSocketState.Open)
        {
            return false;
        }

        var buffer = Encoding.UTF8.GetBytes(jsonFrame);
        await socket.SendAsync(new ArraySegment<byte>(buffer), WebSocketMessageType.Text, true, cancellationToken);
        return true;
    }
}
