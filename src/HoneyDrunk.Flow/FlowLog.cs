using HoneyDrunk.Flow.Abstractions;
using Microsoft.Extensions.Logging;

namespace HoneyDrunk.Flow;

/// <summary>
/// Log messages. They carry operations, ids, names, attempts, statuses, codes, outcomes and exception type names,
/// never an input, an output, a signal payload or an exception message, and no exception object is passed to the
/// logger (ADR-0024 D10). Nothing is logged above Warning.
/// </summary>
internal static partial class FlowLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "Workflow {Operation} of instance {InstanceId} ({WorkflowName} version {WorkflowVersion}) ended with status {Status}, code {Code}, outcome {Outcome}")]
    public static partial void Operation(ILogger logger, string operation, string instanceId, string workflowName, int workflowVersion, WorkflowStatus status, string? code, string outcome);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Workflow {Operation} of instance {InstanceId} found no instance, outcome {Outcome}")]
    public static partial void NotFound(ILogger logger, string operation, string instanceId, string outcome);

    [LoggerMessage(EventId = 3, Level = LogLevel.Debug, Message = "Workflow {Operation} of instance {InstanceId} ended with outcome {Outcome} after {ExceptionType}")]
    public static partial void OperationFailed(ILogger logger, string operation, string instanceId, string outcome, string exceptionType);

    [LoggerMessage(EventId = 4, Level = LogLevel.Debug, Message = "Step {StepName} of instance {InstanceId} ({WorkflowName} version {WorkflowVersion}) ran attempt {Attempt} with code {Code}, outcome {Outcome}")]
    public static partial void StepExecuted(ILogger logger, string instanceId, string workflowName, int workflowVersion, string stepName, int attempt, string? code, string outcome);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Step {StepName} of instance {InstanceId} ({WorkflowName} version {WorkflowVersion}) failed its retry budget at attempt {Attempt} with code {Code} (exception type {ExceptionType})")]
    public static partial void StepFailedItsBudget(ILogger logger, string instanceId, string workflowName, int workflowVersion, string stepName, int attempt, string? code, string? exceptionType);

    [LoggerMessage(EventId = 6, Level = LogLevel.Debug, Message = "Compensation of step {StepName} of instance {InstanceId} ({WorkflowName} version {WorkflowVersion}) ended with outcome {Outcome}")]
    public static partial void CompensationRan(ILogger logger, string instanceId, string workflowName, int workflowVersion, string stepName, string outcome);

    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "Compensation of step {StepName} of instance {InstanceId} ({WorkflowName} version {WorkflowVersion}) threw {ExceptionType}")]
    public static partial void CompensationFailed(ILogger logger, string instanceId, string workflowName, int workflowVersion, string stepName, string exceptionType);
}
