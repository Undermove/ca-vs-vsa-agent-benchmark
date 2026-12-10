using Microsoft.EntityFrameworkCore;
using Web.Api.Features.Bookings;
using Web.Api.Features.Members;
using Web.Api.Features.Rooms;

namespace Web.Api.Database;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<Room> Rooms { get; set; }

    public DbSet<Member> Members { get; set; }

    public DbSet<Booking> Bookings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        modelBuilder.HasDefaultSchema(Schemas.Default);
    }
}
