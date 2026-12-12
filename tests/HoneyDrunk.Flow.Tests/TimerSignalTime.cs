using System.Threading.Channels;

namespace HoneyDrunk.Flow.Tests;

/// <summary>
/// A clock that forwards to another and signals each time a timer is created on it, so a test can wait for the
/// engine's retry delay to be pending before it advances the fake clock, instead of polling.
/// </summary>
internal sealed class TimerSignalTime : TimeProvider
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    private readonly TimeProvider inner;
    private readonly Channel<bool> created = Channel.CreateUnbounded<bool>();

    /// <summary>Initializes a new instance of the <see cref="TimerSignalTime"/> class.</summary>
    /// <param name="inner">The clock to forward to.</param>
    public TimerSignalTime(TimeProvider inner) => this.inner = inner;

    /// <inheritdoc />
    public override long TimestampFrequency => this.inner.TimestampFrequency;

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => this.inner.LocalTimeZone;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => this.inner.GetUtcNow();

    /// <inheritdoc />
    public override long GetTimestamp() => this.inner.GetTimestamp();

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = this.inner.CreateTimer(callback, state, dueTime, period);
        this.created.Writer.TryWrite(true);
        return timer;
    }

    /// <summary>Waits, for a bounded time, until a timer has been created that this method has not yet reported.</summary>
    /// <returns>A task that fails with a timeout if no timer is created.</returns>
    public async Task NextTimerAsync()
    {
        using var timeout = new CancellationTokenSource(Bound);
        try
        {
            await this.created.Reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("No timer was created within the bound.");
        }
    }
}
