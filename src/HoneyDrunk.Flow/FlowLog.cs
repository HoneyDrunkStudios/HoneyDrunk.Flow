using HoneyDrunk.Flow.Abstractions;
using Microsoft.Extensions.Logging;

namespace HoneyDrunk.Flow;

/// <summary>Log messages. They carry the operation, the instance id and the resulting status, never an input, an output or a signal payload (ADR-0024 D10).</summary>
internal static partial class FlowLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "Workflow {Operation} of instance {InstanceId} ended with status {Status}")]
    public static partial void Operation(ILogger logger, string operation, string instanceId, WorkflowStatus status);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Workflow {Operation} of instance {InstanceId} found no instance")]
    public static partial void NotFound(ILogger logger, string operation, string instanceId);
}
