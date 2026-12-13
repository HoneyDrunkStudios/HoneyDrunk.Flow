# HoneyDrunk.Flow

The workflow node of the HoneyDrunk Grid (ADR-0024). It is a small in-process workflow engine: a host hands it a definition, an ordered list of steps, and the engine runs the steps one after another. It saves the instance before every step and again after it, rests when a step asks to wait, resumes on the host's signal, retries a failing step and compensates the completed steps in reverse order when the instance fails or is cancelled.

Version 0.1.1 is the first slice. It holds the same code as 0.1.0, whose release reached the package feed for `HoneyDrunk.Flow` only; use 0.1.1 of all four packages. It is not published until the owner cuts a release.

## Packages

| Package | What it is | HoneyDrunk dependencies |
|---|---|---|
| `HoneyDrunk.Flow.Abstractions` | The contracts: `IWorkflowEngine`, `IWorkflow`, `IWorkflowStep`, `ICompensation`, `IWorkflowState`, the records, `FlowLimits`, `FlowRefusals` and `FlowCodes`. Downstream nodes compile against this package only | none |
| `HoneyDrunk.Flow` | The runtime: the engine, its metadata-only telemetry and logs, and `AddHoneyDrunkFlow<TState>()` | `HoneyDrunk.Flow.Abstractions`, `HoneyDrunk.Kernel.Abstractions` |
| `HoneyDrunk.Flow.Providers.InMemory` | A thread-safe in-memory state for tests and local development. Not for production | `HoneyDrunk.Flow.Abstractions` |
| `HoneyDrunk.Flow.Providers.Data` | A durable state over HoneyDrunk.Data's Entity Framework layer, with the SQL Server table scripts. No database driver | `HoneyDrunk.Flow.Abstractions`, `HoneyDrunk.Data.EntityFramework` |

Providers reference the Abstractions package and never the runtime. Each package has its own README and changelog.

## An example

A workflow is a class. The host keeps the definition and passes it to every engine call; the engine stores only where an instance stands. This one has three steps and rests at `charge` until the host signals that payment arrived:

```csharp
sealed class OrderFulfilment : IWorkflow
{
    public string Name => "order-fulfilment";
    public int Version => 1;
    public IReadOnlyList<IWorkflowStep> Steps { get; } = [new OrderStep("reserve"), new OrderStep("charge", waitsFor: "awaiting_payment"), new OrderStep("ship")];
}
sealed class OrderStep(string name, string? waitsFor = null) : IWorkflowStep
{
    public string Name => name;
    public StepRetry Retry => StepRetry.None;
    public ICompensation? Compensation => null;
    public Task<StepResult> ExecuteAsync(StepContext context, CancellationToken cancellationToken) =>
        Task.FromResult(waitsFor is not null && context.Signal?.Name != "payment-received" ? StepResult.Waiting(waitsFor) : StepResult.Completed());
}
// With the services of "Host composition" below registered, in-memory state included:
var engine = scope.ServiceProvider.GetRequiredService<IWorkflowEngine>();
var workflow = new OrderFulfilment();
var resting = await engine.StartAsync(workflow, new WorkflowStart("order:42", null, "corr-1"));   // Waiting at "charge", code "awaiting_payment"
var done = await engine.ResumeAsync(workflow, "order:42", new WorkflowSignal("payment-received")); // Completed
```

`tests/HoneyDrunk.Flow.Tests/ReadmeExampleTests.cs` runs this code on the in-memory provider and fails when a line of the example above is missing from the test, so the example cannot drift from the API.

## Host composition

The engine needs two things from the host: Kernel's `ITelemetryActivityFactory` and an `ILogger<>`. `AddHoneyDrunkFlow<TState>()` registers neither, and `IWorkflowEngine` cannot be resolved without them. A host registers them, a state provider and the runtime:

```csharp
services.AddHoneyDrunkNode(...).AddTelemetry();   // Kernel: ITelemetryActivityFactory
services.AddLogging();                            // any registration of ILogger<> works
services.AddFlowDataProvider(options => options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
services.AddHoneyDrunkFlow<DataWorkflowState>();
```

`IWorkflowEngine` is scoped; resolve it from a scope. For tests and local development the in-memory setup drops only the `AddFlowDataProvider(...)` line and registers `services.AddHoneyDrunkFlow<InMemoryWorkflowState>()` in place of the last one; the telemetry and logging registrations stay. The example's test registers a recording `ITelemetryActivityFactory` and `NullLogger<>` in their place. The runtime README lists what each engine call does; the Data provider README holds the table, the SQL Server scripts and the concurrency behaviour.

A host that runs outside an HTTP request (a job or worker) needs Kernel's scoped grid-context accessor in place of its default, and a context set around each engine call, because Kernel's default accessor reads the current request.

## The host's duty: one engine call per instance at a time

The engine is in-process and holds no lock and no lease, and it cannot tell a call that died from one still running. So a resume, pause or cancel on a `Running` instance takes it over, even with a step in flight, and the host makes one engine call at a time for an instance, pause and cancel included. When two calls overlap anyway, the call that saved last keeps the instance and the other throws `WorkflowConflictException` at its next save, after its step may have run; nothing is retried, so a step can run twice. A step the engine started and never saw report is run again on the next resume, with `StepContext.WasInterrupted` set: only the step knows whether repeating its work is safe.

## Limits

Every record checks its bounds in its constructor and throws an `ArgumentException` that names the parameter and never echoes the value. The bounds are in `FlowLimits`:

| What | Limit |
|---|---|
| Instance id | 1 to 128 characters of `a-z`, `0-9`, `.`, `_`, `:` and `-`, starting with a letter or digit |
| Workflow, step and signal names | The same characters, 1 to 64 |
| Codes (waiting, pause, cancel, failure) | 1 to 64 characters of `a-z`, `0-9` and `_` |
| Steps in a definition | 1 to 32, names unique; the version is 1 or more |
| Input, a step's output, a signal's payload | A JSON object of at most 4,000 characters, nested at most 32 levels. A scalar or an array is refused |
| Correlation and causation ids | 1 to 128 characters, no control character |
| Retry | 1 to 10 attempts; a delay of 0 to 5 minutes |

No payload reaches a log, a telemetry tag or an exception message: an input, an output and a signal payload stay out of all three.

## What the first slice leaves out

- An agent step. A step is a class the host writes; no adapter that calls an agent ships.
- Composition with Operator. The engine makes no budget, circuit-breaker or audit call, and an approval resume is not part of it.
- Message steps and sagas that span hosts.
- A cross-host engine. The engine runs in the host's process.
- A list query. An instance is read by its id only; a host that needs "which instances wait" keeps that fact itself.
- Migrations. The Data provider ships SQL Server table scripts for the host's database project.

## Build and test

```bash
dotnet test HoneyDrunk.Flow.slnx -c Release
dotnet pack HoneyDrunk.Flow.slnx -c Release -o artifacts
```

The SQL Server tests are outside the solution; see the Data provider README.
