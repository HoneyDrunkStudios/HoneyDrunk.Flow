using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Tests;

/// <summary>A compensation that can be told to throw with a given message, to prove the message reaches no telemetry.</summary>
internal sealed class SentinelCompensation : ICompensation
{
    private readonly string message;

    /// <summary>Initializes a new instance of the <see cref="SentinelCompensation"/> class.</summary>
    /// <param name="message">The message of the exception it throws.</param>
    public SentinelCompensation(string message) => this.message = message;

    /// <summary>Gets or sets a value indicating whether the compensation throws.</summary>
    public bool Throws { get; set; }

    /// <summary>Gets how many times the compensation was called.</summary>
    public int Calls { get; private set; }

    /// <inheritdoc />
    public Task CompensateAsync(CompensationContext context, CancellationToken cancellationToken)
    {
        this.Calls++;
        return this.Throws ? throw new InvalidOperationException(this.message) : Task.CompletedTask;
    }
}
