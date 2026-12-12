using HoneyDrunk.Flow.Abstractions;

namespace HoneyDrunk.Flow.Tests;

/// <summary>
/// A step that answers from a queue of results, exceptions or functions, one per execution, and records every
/// <see cref="StepContext"/> it is given. A step with an empty queue completes with no output.
/// </summary>
internal sealed class ScriptedStep : IWorkflowStep
{
    private readonly Queue<Func<StepContext, CancellationToken, Task<StepResult>>> script = new();
    private readonly List<StepContext> contexts = [];

    /// <summary>Initializes a new instance of the <see cref="ScriptedStep"/> class.</summary>
    /// <param name="name">The step name.</param>
    public ScriptedStep(string name) => this.Name = name;

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public StepRetry Retry { get; init; } = StepRetry.None;

    /// <inheritdoc />
    public ICompensation? Compensation { get; init; }

    /// <summary>Gets the contexts the step ran with, in order.</summary>
    public IReadOnlyList<StepContext> Contexts
    {
        get
        {
            lock (this.contexts)
            {
                return [.. this.contexts];
            }
        }
    }

    /// <summary>Queues the answer for the next execution.</summary>
    /// <param name="result">The result.</param>
    /// <returns>This step.</returns>
    public ScriptedStep Then(StepResult result) => this.Then((_, _) => Task.FromResult(result));

    /// <summary>Queues a function that answers the next execution.</summary>
    /// <param name="answer">The function.</param>
    /// <returns>This step.</returns>
    public ScriptedStep Then(Func<StepContext, CancellationToken, Task<StepResult>> answer)
    {
        lock (this.script)
        {
            this.script.Enqueue(answer);
        }

        return this;
    }

    /// <inheritdoc />
    public async Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken)
    {
        lock (this.contexts)
        {
            this.contexts.Add(context);
        }

        Func<StepContext, CancellationToken, Task<StepResult>>? answer = null;
        lock (this.script)
        {
            if (this.script.Count > 0)
            {
                answer = this.script.Dequeue();
            }
        }

        return answer is null ? StepResult.Completed() : await answer(context, cancellationToken);
    }
}
