using Billing.API.Models;
using Xunit;

namespace EVCharging.Tests;

/// <summary>
/// Bộ kiểm thử đơn vị cho Billing.API: Quy tắc nghiệp vụ Ví điện tử (Wallet) và Hóa đơn (Invoice).
/// </summary>
public class BillingDomainTests
{
    [Fact]
    public void Wallet_TopUpAndDeduct_ShouldMaintainAccurateBalance()
    {
        var wallet = new Wallet("driver-01", 100_000m);

        wallet.TopUp(50_000m);
        Assert.Equal(150_000m, wallet.Balance);

        var deducted = wallet.TryDeduct(45_000m);
        Assert.True(deducted);
        Assert.Equal(105_000m, wallet.Balance);

        // Số dư không đủ -> TryDeduct trả về false mà không làm sập tiến trình
        Assert.False(wallet.TryDeduct(200_000m));
        Assert.Equal(105_000m, wallet.Balance);

        // Deduct nghiêm ngặt phải ném InvalidOperationException
        Assert.Throws<InvalidOperationException>(() => wallet.Deduct(200_000m));
        Assert.Throws<ArgumentOutOfRangeException>(() => wallet.TopUp(-5000m));
    }

    [Fact]
    public void Invoice_ShouldComputeAmountWithMinimumFloorAndStatusTransitions()
    {
        // Phiên sạc 10 phút * 5,000đ = 50,000đ
        var invoice = new Invoice("VINFAST_HN_01", 10.0, 5000m, "driver-01", 2.5, 1000m);
        Assert.Equal(50_000m, invoice.TotalAmount);
        Assert.Equal("Pending", invoice.Status);

        invoice.MarkAsPaid();
        Assert.Equal("Paid", invoice.Status);

        // Phiên sạc quá ngắn (0.05 phút = 250đ) -> áp mức sàn tối thiểu 1,000đ
        var shortInvoice = new Invoice("VINFAST_HN_01", 0.05, 5000m, "driver-01", 0.01, 1000m);
        Assert.Equal(1000m, shortInvoice.TotalAmount);
    }
}
