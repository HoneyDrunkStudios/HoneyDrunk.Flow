namespace HoneyDrunk.Flow.Tests;

/// <summary>The <c>order-fulfilment</c> definition (reserve, charge, ship) with a scripted compensation on the named steps.</summary>
internal sealed class CompensatingWorkflow
{
    private readonly Dictionary<string, ScriptedCompensation> compensations = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="CompensatingWorkflow"/> class.</summary>
    /// <param name="compensatedSteps">The names of the steps that get a compensation.</param>
    public CompensatingWorkflow(params string[] compensatedSteps)
    {
        foreach (var name in compensatedSteps)
        {
            this.compensations[name] = new ScriptedCompensation(name, this.Journal);
        }

        this.Workflow = new ScriptedWorkflow(
            "order-fulfilment",
            1,
            new[] { "reserve", "charge", "ship" }.Select(name => new ScriptedStep(name) { Compensation = this.compensations.GetValueOrDefault(name) }));
    }

    /// <summary>Gets the definition.</summary>
    public ScriptedWorkflow Workflow { get; }

    /// <summary>Gets the names of the steps whose compensation was called, in call order.</summary>
    public List<string> Journal { get; } = [];

    /// <summary>Returns the compensation of a step.</summary>
    /// <param name="stepName">The step name.</param>
    /// <returns>The compensation.</returns>
    public ScriptedCompensation Compensation(string stepName) => this.compensations[stepName];
}
