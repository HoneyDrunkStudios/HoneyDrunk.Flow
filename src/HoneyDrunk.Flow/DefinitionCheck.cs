using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow;

/// <summary>
/// The pure checks of a definition against the limits, and of a definition against a stored instance. A refusal
/// states the rule and its code and may name the instance id and the workflow name, never a payload (ADR-0024 D10).
/// </summary>
internal static class DefinitionCheck
{
    /// <summary>Refuses a definition outside the limits: a name or version out of range, no step, more than 32 steps, a step with no name of its own or a missing retry.</summary>
    /// <param name="workflow">The definition.</param>
    /// <exception cref="WorkflowRefusedException">The definition breaks a limit (<see cref="FlowRefusals.InvalidDefinition"/>).</exception>
    public static void Validate(IWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        var name = workflow.Name;
        if (!ArgumentChecks.IsName(name))
        {
            throw Invalid("a workflow name is 1 to 64 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9");
        }

        if (workflow.Version < 1)
        {
            throw Invalid("a workflow version is 1 or more");
        }

        var steps = workflow.Steps;
        if (steps is null || steps.Count is < 1 or > FlowLimits.MaxSteps)
        {
            throw Invalid("a workflow has 1 to 32 steps");
        }

        if (steps.Any(step => step is null || step.Retry is null || !ArgumentChecks.IsName(step.Name)))
        {
            throw Invalid("a step has a name of 1 to 64 characters of a-z, 0-9, '.', '_', ':' or '-', starting with a-z or 0-9, and a retry");
        }

        if (steps.Select(step => step.Name).Distinct(StringComparer.Ordinal).Count() != steps.Count)
        {
            throw Invalid("step names are unique within a workflow");
        }
    }

    /// <summary>Refuses a stored instance the definition cannot continue.</summary>
    /// <param name="workflow">The definition, already validated.</param>
    /// <param name="instance">The stored instance.</param>
    /// <exception cref="WorkflowRefusedException">
    /// The instance was started under another workflow name or version, is past the definition's steps, holds a number of
    /// completed steps other than its position, completed a step the definition names otherwise at that position, or rests on a step the definition names otherwise
    /// (<see cref="FlowRefusals.DefinitionMismatch"/>).
    /// </exception>
    public static void AgainstInstance(IWorkflow workflow, WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(instance);
        var mismatch = FindMismatch(workflow, instance);
        if (mismatch is not null)
        {
            throw new WorkflowRefusedException(
                FlowRefusals.DefinitionMismatch,
                "The workflow instance '" + instance.InstanceId + "' cannot be continued under workflow '" + workflow.Name + "' version " + workflow.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + mismatch + " (" + FlowRefusals.DefinitionMismatch + ").");
        }
    }

    private static string? FindMismatch(IWorkflow workflow, WorkflowInstance instance)
    {
        var steps = workflow.Steps;
        var completed = instance.Status == WorkflowStatus.Completed;
        if (!string.Equals(instance.WorkflowName, workflow.Name, StringComparison.Ordinal))
        {
            return "the workflow name differs";
        }

        if (instance.WorkflowVersion != workflow.Version)
        {
            return "the workflow version differs";
        }

        if (instance.CurrentStep > steps.Count || (!completed && instance.CurrentStep == steps.Count))
        {
            return "the instance is past the definition's steps";
        }

        if (instance.Steps.Count < instance.CurrentStep || (!completed && instance.Steps.Count != instance.CurrentStep))
        {
            return "the instance's completed steps do not match its position";
        }

        for (var index = 0; index < instance.Steps.Count; index++)
        {
            if (index >= steps.Count || !string.Equals(instance.Steps[index].Name, steps[index].Name, StringComparison.Ordinal))
            {
                return "a completed step is not the step the definition holds at its position";
            }
        }

        return !completed && !string.Equals(instance.CurrentStepName, steps[instance.CurrentStep].Name, StringComparison.Ordinal)
            ? "the step at the instance's position is not the step it rested on"
            : null;
    }

    private static WorkflowRefusedException Invalid(string rule) =>
        new(FlowRefusals.InvalidDefinition, "The workflow definition is refused: " + rule + " (" + FlowRefusals.InvalidDefinition + ").");
}
