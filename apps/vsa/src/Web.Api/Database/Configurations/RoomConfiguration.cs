using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Web.Api.Features.Rooms;

namespace Web.Api.Database.Configurations;

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Name).HasMaxLength(100);

        builder.Property(r => r.HourlyRate).HasPrecision(10, 2);

        builder.HasIndex(r => r.Name).IsUnique();
    }
}
