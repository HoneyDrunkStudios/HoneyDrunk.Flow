using HoneyDrunk.Flow.Abstractions.Tests.ContractShape;
using System.Reflection;
using Xunit;

namespace HoneyDrunk.Flow.Abstractions.Tests;

/// <summary>The contract-shape canary for the frozen Flow surfaces (ADR-0024 D11, invariant 157).</summary>
public sealed class ContractShapeTests
{
    private const string BaselinePath = "api/HoneyDrunk.Flow.Abstractions.contract-shape.txt";

    private static readonly Type[] Roots =
    [
        typeof(IWorkflowEngine),
        typeof(IWorkflow),
        typeof(IWorkflowStep),
        typeof(ICompensation),
    ];

    /// <summary>
    /// The frozen contracts match the committed shape. Set <c>HONEYDRUNK_UPDATE_CONTRACT_SHAPE=1</c>
    /// to regenerate it, which is refused unless <c>Version</c> has risen.
    /// </summary>
    [Fact]
    [Trait("Category", "ContractShape")]
    public void Contract_shape_matches_the_frozen_file()
    {
        var shape = "# package: HoneyDrunk.Flow.Abstractions\n"
            + "# roots: " + string.Join(", ", Roots.Select(root => root.Name)) + "\n"
            + ContractShapeRenderer.Render(Roots);
        var baseline = Path.Join(RepositoryRoot.Find(), BaselinePath.Replace('/', Path.DirectorySeparatorChar));
        var informational = typeof(IWorkflowEngine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? throw new InvalidOperationException("The Abstractions assembly has no informational version.");
        var update = Environment.GetEnvironmentVariable("HONEYDRUNK_UPDATE_CONTRACT_SHAPE") == "1";

        var (passed, message) = ContractShapeCheck.Verify(shape, baseline, informational.Split('+')[0], update);

        Assert.True(passed, message);
    }

    /// <summary>The state surface is a provider seam outside the canary (ADR-0024 D11): the frozen file does not name it or its records.</summary>
    [Fact]
    [Trait("Category", "ContractShape")]
    public void The_state_surface_is_outside_the_frozen_file()
    {
        var baseline = File.ReadAllText(Path.Join(RepositoryRoot.Find(), BaselinePath.Replace('/', Path.DirectorySeparatorChar)));

        Assert.DoesNotContain("IWorkflowState", baseline, StringComparison.Ordinal);
        Assert.DoesNotContain("WorkflowInstance", baseline, StringComparison.Ordinal);
        Assert.DoesNotContain("StepRecord", baseline, StringComparison.Ordinal);
        Assert.Contains("type HoneyDrunk.Flow.Abstractions.IWorkflowEngine: interface", baseline, StringComparison.Ordinal);
        Assert.Contains("type HoneyDrunk.Flow.Abstractions.StepContext: sealed class", baseline, StringComparison.Ordinal);
    }
}
