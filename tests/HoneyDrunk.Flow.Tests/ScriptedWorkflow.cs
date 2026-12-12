using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Tests;

/// <summary>A definition over scripted steps.</summary>
internal sealed class ScriptedWorkflow : IWorkflow
{
    private readonly List<IWorkflowStep> steps;

    /// <summary>Initializes a new instance of the <see cref="ScriptedWorkflow"/> class.</summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="version">The workflow version.</param>
    /// <param name="steps">The steps, in order.</param>
    public ScriptedWorkflow(string name, int version, IEnumerable<IWorkflowStep> steps)
    {
        this.Name = name;
        this.Version = version;
        this.steps = [.. steps];
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public int Version { get; }

    /// <inheritdoc />
    public IReadOnlyList<IWorkflowStep> Steps => this.steps;

    /// <summary>Makes the <c>order-fulfilment</c> workflow, version 1, with one scripted step per name.</summary>
    /// <param name="stepNames">The step names.</param>
    /// <returns>The definition.</returns>
    public static ScriptedWorkflow Of(params string[] stepNames) =>
        new("order-fulfilment", 1, stepNames.Select(name => new ScriptedStep(name)));

    /// <summary>Makes the <c>order-fulfilment</c> workflow with the usual three steps: reserve, charge and ship.</summary>
    /// <returns>The definition.</returns>
    public static ScriptedWorkflow Usual() => Of("reserve", "charge", "ship");

    /// <summary>Returns the scripted step with a name.</summary>
    /// <param name="name">The step name.</param>
    /// <returns>The step.</returns>
    public ScriptedStep Step(string name) => this.steps.OfType<ScriptedStep>().Single(step => step.Name == name);

    /// <summary>Makes a definition with the same steps under another name and version.</summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="version">The workflow version.</param>
    /// <returns>The definition.</returns>
    public ScriptedWorkflow Renamed(string name, int version) => new(name, version, this.steps);

    /// <summary>Makes a definition with the same name and version and these steps.</summary>
    /// <param name="stepsOfOther">The steps.</param>
    /// <returns>The definition.</returns>
    public ScriptedWorkflow WithSteps(IEnumerable<IWorkflowStep> stepsOfOther) => new(this.Name, this.Version, stepsOfOther);
}
