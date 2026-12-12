namespace HoneyDrunk.Flow.Abstractions;

/// <summary>The engine refused an operation. <see cref="Code"/> is one of <see cref="FlowRefusals"/>.</summary>
public sealed class WorkflowRefusedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="WorkflowRefusedException"/> class.</summary>
    public WorkflowRefusedException()
        : this(FlowRefusals.InvalidDefinition, "The operation was refused.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowRefusedException"/> class.</summary>
    /// <param name="message">A message that carries no payload.</param>
    public WorkflowRefusedException(string message)
        : this(FlowRefusals.InvalidDefinition, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowRefusedException"/> class.</summary>
    /// <param name="message">A message that carries no payload.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public WorkflowRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
        this.Code = FlowRefusals.InvalidDefinition;
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowRefusedException"/> class.</summary>
    /// <param name="code">The refusal code, one of <see cref="FlowRefusals"/>: 1 to 64 characters of <c>a-z</c>, <c>0-9</c> or <c>_</c>.</param>
    /// <param name="message">A message that carries no payload.</param>
    public WorkflowRefusedException(string code, string message)
        : base(message)
    {
        this.Code = FlowValidation.Code(code, nameof(code));
    }

    /// <summary>Gets the refusal code, one of <see cref="FlowRefusals"/>.</summary>
    public string Code { get; } = FlowRefusals.InvalidDefinition;
}
