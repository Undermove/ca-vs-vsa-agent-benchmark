using Domain.Bookings;
using Domain.Members;
using Domain.Rooms;
using Microsoft.EntityFrameworkCore;

namespace Application.Abstractions.Data;

public interface IApplicationDbContext
{
    DbSet<Room> Rooms { get; }

    DbSet<Member> Members { get; }

    DbSet<Booking> Bookings { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
