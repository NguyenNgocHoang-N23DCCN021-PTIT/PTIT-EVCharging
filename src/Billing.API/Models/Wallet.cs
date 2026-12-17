using SharedKernel;

namespace Billing.API.Models;

/// <summary>
/// Thực thể Ví điện tử nội bộ (Aggregate Root theo chuẩn DDD).
/// Mọi thao tác thay đổi số dư (Nạp tiền / Trừ tiền) đều được đóng gói kiểm soát chặt chẽ bên trong Model.
/// </summary>
public class Wallet : Entity<Guid>, IAggregateRoot
{
    // Mã định danh chủ ví (UserId từ Identity.API hoặc ChargerId fallback)
    public string UserId { get; private set; } = string.Empty;

    // Số dư hiện tại tính bằng VNĐ (sử dụng kiểu decimal tuyệt đối chính xác cho tiền tệ)
    public decimal Balance { get; private set; }

    // Thời điểm biến động số dư gần nhất
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    protected Wallet() { }

    public Wallet(string userId, decimal initialBalance)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("UserId của ví không được để trống.", nameof(userId));
        if (initialBalance < 0)
            throw new ArgumentOutOfRangeException(nameof(initialBalance), "Số dư khởi tạo không được âm.");

        Id = Guid.NewGuid();
        UserId = userId.Trim();
        Balance = initialBalance;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Nạp thêm tiền vào Ví điện tử
    /// </summary>
    public void TopUp(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Số tiền nạp phải lớn hơn 0.");

        Balance += amount;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Kiểm tra và thực hiện trừ tiền an toàn, trả về false nếu số dư không đủ (tránh ném exception làm kẹt hàng đợi).
    /// </summary>
    public bool TryDeduct(decimal amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Số tiền thanh toán không được âm.");

        if (Balance < amount)
            return false;

        Balance -= amount;
        UpdatedAt = DateTime.UtcNow;
        return true;
    }

    /// <summary>
    /// Hành vi rút tiền nghiêm ngặt: ném InvalidOperationException nếu số dư không đủ.
    /// </summary>
    public void Deduct(decimal amount)
    {
        if (!TryDeduct(amount))
        {
            throw new InvalidOperationException("Số dư trong ví không đủ để thanh toán!");
        }
    }
}
