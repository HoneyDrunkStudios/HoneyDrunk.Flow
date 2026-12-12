using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Tests;

/// <summary>A compensation that records its step name in a shared journal and the context it was given, and can be told to throw.</summary>
internal sealed class ScriptedCompensation : ICompensation
{
    private readonly string stepName;
    private readonly List<string> journal;
    private readonly List<CompensationContext> contexts = [];

    /// <summary>Initializes a new instance of the <see cref="ScriptedCompensation"/> class.</summary>
    /// <param name="stepName">The step this compensation belongs to.</param>
    /// <param name="journal">The journal every compensation of a definition appends to, in call order.</param>
    public ScriptedCompensation(string stepName, List<string> journal)
    {
        this.stepName = stepName;
        this.journal = journal;
    }

    /// <summary>Gets or sets a value indicating whether the compensation throws after it has been recorded.</summary>
    public bool Throws { get; set; }

    /// <summary>Gets the contexts the compensation was called with, in order.</summary>
    public IReadOnlyList<CompensationContext> Contexts => this.contexts;

    /// <inheritdoc />
    public Task CompensateAsync(CompensationContext context, CancellationToken cancellationToken)
    {
        this.contexts.Add(context);
        this.journal.Add(this.stepName);
        return this.Throws ? throw new InvalidOperationException("the compensation could not run") : Task.CompletedTask;
    }
}
