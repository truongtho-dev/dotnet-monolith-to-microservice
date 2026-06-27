using Microsoft.EntityFrameworkCore;
using PDX.Api.Common;
using PDX.Api.Data;
using PDX.Api.Modules.Payment;
using Xunit;

namespace PDX.Api.UnitTests;

public class PaymentServiceTests
{
    // The decline/validation rules run before touching the DB, so an InMemory context suffices.
    private static PaymentService NewService() =>
        new(new PdxDbContext(new DbContextOptionsBuilder<PdxDbContext>()
            .UseInMemoryDatabase("payment-tests-" + Guid.NewGuid())
            .Options));

    [Fact]
    public async Task Charge_WhenAmountExceedsLimit_ThrowsPaymentDeclined()
    {
        var service = NewService();

        await Assert.ThrowsAsync<PaymentDeclinedException>(
            () => service.ChargeAsync(Guid.NewGuid(), Guid.NewGuid(), amount: 10_001m));
    }

    [Fact]
    public async Task Charge_WithNonPositiveAmount_ThrowsArgument()
    {
        var service = NewService();

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.ChargeAsync(Guid.NewGuid(), Guid.NewGuid(), amount: 0m));
    }

    [Fact]
    public async Task Charge_WithValidAmount_ReturnsCapturedPayment()
    {
        var service = NewService();

        var payment = await service.ChargeAsync(Guid.NewGuid(), Guid.NewGuid(), amount: 500m);

        Assert.Equal(PaymentStatus.Captured, payment.Status);
        Assert.Equal(500m, payment.Amount);
    }
}
