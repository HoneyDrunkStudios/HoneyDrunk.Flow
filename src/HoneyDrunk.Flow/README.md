# HoneyDrunk.Flow

The in-process workflow engine behind the Flow contracts (ADR-0024). A host hands it a workflow definition, a class that implements `IWorkflow`, and the engine runs the definition's steps in order. It saves the instance before every step, marked in flight, and again after it reports, so a process that exits mid-run leaves the instance where a later call can find it.

This first slice runs steps in order, retries and compensates, and rests when a step waits:

| Call | What it does |
|---|---|
| `StartAsync` | Creates the instance at step 0 and runs steps until one waits or the last completes. An id that exists is not started again: its snapshot is returned. |
| `ResumeAsync` | Runs the waiting, paused or running step again with the host's signal, then the steps after it. A step the engine left in flight is told it was interrupted. A completed, failed or cancelled instance is returned unchanged. |
| `PauseAsync` | A running or waiting instance becomes paused with the reason code, keeping its in-flight mark. A paused or finished instance is returned unchanged; a failing or cancelling one is `not_pausable`. |
| `CancelAsync` | A running, waiting or paused instance becomes cancelling with the reason code, its completed steps are compensated in reverse order, and it ends cancelled. A cancelling instance (a walk that stopped) continues its walk to cancelled and keeps its first reason code. A finished instance is returned unchanged; a failing one is `not_resumable`. The step in flight when the instance is cancelled has no record and is not compensated: resume it first if its work must be undone, or have the step undo its own partial work. |
| `CompensateAsync` | Continues the compensation walk of a failing or cancelling instance where it stopped, then ends it failed or cancelled. Any other instance is returned unchanged. |
| `GetStatusAsync` | Returns the snapshot of an instance, or null. It needs no definition: the instance records the name of the step it rests on. |

A step that fails, or throws (code `step_threw`), is executed again after its retry delay, at most `MaxAttempts` times per engine call; a resume starts a new budget while the stored attempt keeps counting. When the budget is spent the instance becomes failing with the step's code, its completed steps are compensated in reverse order, and it ends failed. The failing step has no record and is not compensated. A compensation that throws stops the walk and the instance stays failing or cancelling until `CompensateAsync` continues it.

## Rules the engine keeps

- A definition is checked first against the limits (`invalid_definition`). A stored instance whose workflow name or version differs, that is past the definition's steps, that rests on a step the definition names otherwise, or whose completed step records name a step the definition names otherwise at that position (a renamed completed step) is refused as `definition_mismatch`.
- An id that does not exist is `unknown_instance` on resume, pause, cancel and compensate. Resume of a failing or cancelling instance is `not_resumable`, as is cancel of a failing one. Pause of a failing or cancelling instance is `not_pausable`. Cancel of an instance that is already cancelling continues its compensation walk, as `CompensateAsync` does, keeping the reason code stored by the first cancel (the new code is checked as an argument and not stored).
- One engine call per instance at a time is the host's duty, pause and cancel included. The engine cannot tell a dead call from a live one, so a resume, pause or cancel on a `Running` instance takes it over, even with a step in flight. When two calls overlap, the call that saved last wins and the other throws `WorkflowConflictException` at its next save, after its step may have run; nothing is retried, so a step can run twice.
- The caller's cancellation propagates. A step that ends by throwing the caller's cancellation stays in flight and nothing more is saved, so a later resume tells it so; a step that returns its result (completed, waiting, or failed with its retries used) is recorded anyway and the call then throws `OperationCanceledException` before the next step starts, so a step that ignores its token is not run again. The trade: the save that records a reported step does not observe the caller's token, so it is bounded only by the state provider's own timeouts (for the Data provider, the connection and command timeouts and any retrying strategy the host configured). The token is also checked before every execution of a retried step, so a cancelled caller never runs one more. A failed step that was recorded this way leaves the instance failing until `CompensateAsync` runs the walk. A compensation that returns after the token fired is not recorded as compensated and runs again on the next walk, because the walk's saves keep the caller's token: compensations must be safe to repeat.
- A resume always carries a signal, including to continue a paused or interrupted instance, and the engine hands it to the current step whatever that step waits for: it does not match a signal's name to a wait code. A step that waits for something checks `context.Signal?.Name` itself, as the example in the root README does. A pause replaces the waiting code with the pause's reason until the step waits again.
- A step that throws is recorded by its exception type name only (code `step_threw`), with no message and no stack, because a message may hold a payload. A step logs its own failure if the host needs more.
- A step's causation is the start's for the first step and the previous step's execution id after that. Execution ids are version 7 GUIDs in 32 lower-case hexadecimal digits, made from the engine's clock.
- A malformed instance id or reason code is an `ArgumentException` that names the parameter and never echoes the value.

## Registration

The host registers Kernel's telemetry (`services.AddHoneyDrunkNode(...).AddTelemetry()` gives `ITelemetryActivityFactory`) and logging (`services.AddLogging()`, or any `ILogger<>` registration), then the state provider and the runtime:

```csharp
services.AddHoneyDrunkFlow<InMemoryWorkflowState>();
```

`AddHoneyDrunkFlow<TState>()` registers the state provider `TState` as a singleton (kept if the host registered it first), a scoped `IWorkflowState` that wraps it in a telemetry activity (kept if the host registered its own `IWorkflowState` first: the engine then runs over the host's state and no `flow.state` activity opens), a scoped `IWorkflowEngine` and `TimeProvider.System` (kept if the host registered a clock). Calling it again changes nothing. It registers no logger and no telemetry: the host supplies logging and Kernel's `ITelemetryActivityFactory`. The engine and the wrapper are internal; a host sees `IWorkflowEngine` and `IWorkflowState`.

## Telemetry and logs: metadata only

Activities go through Kernel's `ITelemetryActivityFactory`:

| Activity | Opened | Tags |
|---|---|---|
| `flow.workflow` | once per engine call | `flow.operation` (`start`, `resume`, `pause`, `cancel`, `compensate`, `status`), `flow.instance_id`, and once known `flow.workflow_name`, `flow.workflow_version`, `flow.status`, `flow.code`, `flow.outcome` |
| `flow.step` | once per execution of a step (a retried step opens one per execution) | `flow.instance_id`, `flow.workflow_name`, `flow.workflow_version`, `flow.step_name`, `flow.attempt`, `flow.code` (the waiting or failure code), `flow.outcome` |
| `flow.compensation` | once per compensation call | `flow.instance_id`, `flow.workflow_name`, `flow.workflow_version`, `flow.step_name`, `flow.outcome` |
| `flow.state` | once per state-provider call | `flow.operation` (`find`, `create`, `save`, `delete`), `flow.instance_id`, `flow.provider` (the provider's type name), `flow.outcome` |

`flow.outcome` is `success`, `error` or `cancelled`. A step that ends failed or throws is `error`; a completed or waiting step is `success`. An engine call that throws a refusal, a conflict or any other exception is `error`; the caller's cancellation is `cancelled`. A state call that answers, a lost compare-and-set included, is `success` at the state level.

Logs are one debug line per engine call on every exit path, per step execution and per compensation, and a warning for a step that fails its retry budget and for a compensation that throws. Nothing is logged above warning. A log line names an operation, ids, names, an attempt, a status, a code, an outcome or an exception's type name.

An input, an output, a signal payload or an exception message reaches no activity, no tag, no log line and no exception message the engine throws; no exception object is passed to the logger.

The runtime references `HoneyDrunk.Flow.Abstractions` and `HoneyDrunk.Kernel.Abstractions` only, never a state provider.
