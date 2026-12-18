namespace Rasid.Infrastructure;

/// <summary>
/// The system clock, moved back only inside <see cref="Shift"/>. Filling the demo company uses it so every
/// stamp, invoice number and audit row comes from the real services as if the work happened on earlier days.
/// The offset lives in the current async flow, so requests running at the same time never see it.
/// </summary>
public sealed class ShiftableClock : TimeProvider
{
    private static readonly AsyncLocal<TimeSpan> Offset = new();

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Offset.Value;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public static IDisposable Shift(TimeSpan offset)
    {
        var before = Offset.Value;
        Offset.Value = offset;
        return new Restore(before);
    }

    private sealed class Restore(TimeSpan before) : IDisposable
    {
        public void Dispose() => Offset.Value = before;
    }
}
