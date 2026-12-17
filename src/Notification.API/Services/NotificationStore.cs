using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Notification.API.Options;

namespace Notification.API.Services;

/// <summary>
/// Bản ghi thông báo đã gửi đi tới khách hàng (Push / Email / System).
/// </summary>
public record NotificationRecord(
    Guid Id,
    string RecipientId,
    string Channel,
    string Category,
    string Title,
    string Message,
    DateTime SentAtUtc);

/// <summary>
/// Kho lưu trữ lịch sử thông báo an toàn đa luồng (In-Memory Bounded Store)
/// giúp Mobile App / Admin Portal có thể truy vấn lịch sử thông báo qua REST API.
/// </summary>
public class NotificationStore
{
    private readonly ConcurrentQueue<NotificationRecord> _records = new();
    private readonly int _maxItems;

    public NotificationStore(IOptions<NotificationOptions> options)
    {
        _maxItems = Math.Max(10, options.Value.MaxHistoryItems);
    }

    public NotificationRecord Add(string recipientId, string channel, string category, string title, string message)
    {
        var record = new NotificationRecord(
            Guid.NewGuid(),
            recipientId,
            channel,
            category,
            title,
            message,
            DateTime.UtcNow);

        _records.Enqueue(record);

        // Giới hạn dung lượng bộ đệm chống tràn RAM
        while (_records.Count > _maxItems && _records.TryDequeue(out _)) { }

        return record;
    }

    public IReadOnlyList<NotificationRecord> GetRecent(int take = 50)
        => _records.Reverse().Take(Math.Clamp(take, 1, _maxItems)).ToList();

    public IReadOnlyList<NotificationRecord> GetByRecipient(string recipientId)
        => _records.Reverse()
                   .Where(r => r.RecipientId.Equals(recipientId, StringComparison.OrdinalIgnoreCase))
                   .ToList();
}
