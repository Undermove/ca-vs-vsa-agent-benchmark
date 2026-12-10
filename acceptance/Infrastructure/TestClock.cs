namespace AcceptanceTests.Infrastructure;

/// <summary>A settable clock that, unlike FakeTimeProvider, may move backwards between tests.</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _utcNow = start;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void SetUtcNow(DateTimeOffset value) => _utcNow = value;

    public void SetUtcNow(DateTime utcValue) => _utcNow = new DateTimeOffset(DateTime.SpecifyKind(utcValue, DateTimeKind.Utc));
}
