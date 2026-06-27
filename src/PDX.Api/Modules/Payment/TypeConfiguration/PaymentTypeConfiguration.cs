using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
// Alias avoids the Booking type-vs-namespace clash (PDX.Api.Modules.Booking is also a namespace).
using BookingAggregate = PDX.Api.Modules.Booking.Booking;

namespace PDX.Api.Modules.Payment;

public sealed class PaymentTypeConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        // Cross-module FK to Booking — illustrates the shared-DB coupling.
        builder.HasOne<BookingAggregate>().WithMany().HasForeignKey(x => x.BookingId);
    }
}
