using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Web.Api.Features.Bookings;
using Web.Api.Features.Members;
using Web.Api.Features.Rooms;

namespace Web.Api.Database.Configurations;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.HasKey(b => b.Id);

        builder.Property(b => b.TotalPrice).HasPrecision(10, 2);

        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Room>().WithMany().HasForeignKey(b => b.RoomId);

        builder.HasOne<Member>().WithMany().HasForeignKey(b => b.MemberId);

        builder.HasIndex(b => new { b.RoomId, b.Start });
    }
}
