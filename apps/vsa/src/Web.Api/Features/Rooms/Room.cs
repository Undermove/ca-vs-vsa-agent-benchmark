using Web.Api.Common;

namespace Web.Api.Features.Rooms;

public sealed class Room
{
    private Room()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public int Capacity { get; private set; }

    public decimal HourlyRate { get; private set; }

    public bool IsActive { get; private set; }

    public static Room Create(string name, int capacity, decimal hourlyRate)
    {
        return new Room
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Capacity = capacity,
            HourlyRate = hourlyRate,
            IsActive = true
        };
    }

    public void Update(string name, int capacity, decimal hourlyRate)
    {
        Name = name.Trim();
        Capacity = capacity;
        HourlyRate = hourlyRate;
    }

    public Result Deactivate()
    {
        if (!IsActive)
        {
            return Result.Failure(RoomErrors.AlreadyInactive(Id));
        }

        IsActive = false;

        return Result.Success();
    }
}
