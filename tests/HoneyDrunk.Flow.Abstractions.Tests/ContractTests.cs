using Xunit;

namespace HoneyDrunk.Flow.Abstractions.Tests;

/// <summary>The five surfaces and their members as ADR-0024 D3 pins them.</summary>
public sealed class ContractTests
{
    private const string Token = "System.Threading.CancellationToken";

    /// <summary>The engine, the definition, the step, the compensation and the state have exactly their pinned members.</summary>
    [Fact]
    public void The_five_surfaces_exist_with_their_members()
    {
        Assert.Equal(
            [
                "CancelAsync(HoneyDrunk.Flow.Abstractions.IWorkflow, System.String, System.String, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
                "CompensateAsync(HoneyDrunk.Flow.Abstractions.IWorkflow, System.String, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
                "GetStatusAsync(System.String, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
                "PauseAsync(System.String, System.String, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
                "ResumeAsync(HoneyDrunk.Flow.Abstractions.IWorkflow, System.String, HoneyDrunk.Flow.Abstractions.WorkflowSignal, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
                "StartAsync(HoneyDrunk.Flow.Abstractions.IWorkflow, HoneyDrunk.Flow.Abstractions.WorkflowStart, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowSnapshot]",
            ],
            Members(typeof(IWorkflowEngine)));

        Assert.Equal(
            [
                "get_Name() -> System.String",
                "get_Steps() -> System.Collections.Generic.IReadOnlyList`1[HoneyDrunk.Flow.Abstractions.IWorkflowStep]",
                "get_Version() -> System.Int32",
            ],
            Members(typeof(IWorkflow)));

        Assert.Equal(
            [
                "ExecuteAsync(HoneyDrunk.Flow.Abstractions.StepContext, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.StepResult]",
                "get_Compensation() -> HoneyDrunk.Flow.Abstractions.ICompensation",
                "get_Name() -> System.String",
                "get_Retry() -> HoneyDrunk.Flow.Abstractions.StepRetry",
            ],
            Members(typeof(IWorkflowStep)));

        Assert.Equal(
            ["CompensateAsync(HoneyDrunk.Flow.Abstractions.CompensationContext, " + Token + ") -> System.Threading.Tasks.Task"],
            Members(typeof(ICompensation)));

        Assert.Equal(
            [
                "DeleteAsync(System.String, " + Token + ") -> System.Threading.Tasks.Task`1[System.Boolean]",
                "FindAsync(System.String, " + Token + ") -> System.Threading.Tasks.Task`1[HoneyDrunk.Flow.Abstractions.WorkflowInstance]",
                "TryCreateAsync(HoneyDrunk.Flow.Abstractions.WorkflowInstance, " + Token + ") -> System.Threading.Tasks.Task`1[System.Boolean]",
                "TrySaveAsync(HoneyDrunk.Flow.Abstractions.WorkflowInstance, System.Int64, " + Token + ") -> System.Threading.Tasks.Task`1[System.Boolean]",
            ],
            Members(typeof(IWorkflowState)));
    }

    /// <summary>The status and outcome enums keep their numbers.</summary>
    [Fact]
    public void The_enums_keep_their_numbers()
    {
        Assert.Equal(
            ["Running=0", "Waiting=1", "Paused=2", "Failing=3", "Cancelling=4", "Completed=5", "Failed=6", "Cancelled=7"],
            Enum.GetValues<WorkflowStatus>().Select(value => value + "=" + (int)value));
        Assert.Equal(
            ["Completed=0", "Waiting=1", "Failed=2"],
            Enum.GetValues<StepOutcome>().Select(value => value + "=" + (int)value));
    }

    /// <summary>The refusal and failure codes have their pinned values.</summary>
    [Fact]
    public void The_codes_have_their_pinned_values()
    {
        Assert.Equal("unknown_instance", FlowRefusals.UnknownInstance);
        Assert.Equal("definition_mismatch", FlowRefusals.DefinitionMismatch);
        Assert.Equal("invalid_definition", FlowRefusals.InvalidDefinition);
        Assert.Equal("not_resumable", FlowRefusals.NotResumable);
        Assert.Equal("not_pausable", FlowRefusals.NotPausable);
        Assert.Equal("step_threw", FlowCodes.StepThrew);
    }

    /// <summary>Exceptions carry the instance id or the refusal code and never a payload.</summary>
    [Fact]
    public void Exceptions_carry_their_pinned_data()
    {
        var conflict = new WorkflowConflictException("order:42");
        Assert.Contains("order:42", conflict.Message, StringComparison.Ordinal);

        var refused = new WorkflowRefusedException(FlowRefusals.NotResumable, "The instance cannot be resumed.");
        Assert.Equal("not_resumable", refused.Code);
        Assert.Equal("The instance cannot be resumed.", refused.Message);
    }

    private static string[] Members(Type type) =>
        type.GetMethods()
            .Select(method => method.Name + "(" + string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.ToString())) + ") -> " + method.ReturnType)
            .Order(StringComparer.Ordinal)
            .ToArray();
}
