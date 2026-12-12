# HoneyDrunk.Flow

The in-process workflow engine behind the Flow contracts (ADR-0024). A host hands it a workflow definition, a class that implements `IWorkflow`, and the engine runs the definition's steps in order. It saves the instance before every step, marked in flight, and again after it reports, so a process that exits mid-run leaves the instance where a later call can find it.

This first slice runs steps in order, retries and compensates, and rests when a step waits:

| Call | What it does |
|---|---|
| `StartAsync` | Creates the instance at step 0 and runs steps until one waits or the last completes. An id that exists is not started again: its snapshot is returned. |
| `ResumeAsync` | Runs the waiting, paused or running step again with the host's signal, then the steps after it. A step the engine left in flight is told it was interrupted. A completed, failed or cancelled instance is returned unchanged. |
| `PauseAsync` | A running or waiting instance becomes paused with the reason code, keeping its in-flight mark. A paused or finished instance is returned unchanged; a failing or cancelling one is `not_pausable`. |
| `CancelAsync` | A running, waiting or paused instance becomes cancelling with the reason code, its completed steps are compensated in reverse order, and it ends cancelled. A finished or already cancelling instance is returned unchanged; a failing one is `not_resumable`. |
| `CompensateAsync` | Continues the compensation walk of a failing or cancelling instance where it stopped, then ends it failed or cancelled. Any other instance is returned unchanged. |
| `GetStatusAsync` | Returns the snapshot of an instance, or null. It needs no definition: the instance records the name of the step it rests on. |

A step that fails, or throws (code `step_threw`), is executed again after its retry delay, at most `MaxAttempts` times per engine call; a resume starts a new budget while the stored attempt keeps counting. When the budget is spent the instance becomes failing with the step's code, its completed steps are compensated in reverse order, and it ends failed. The failing step has no record and is not compensated. A compensation that throws stops the walk and the instance stays failing or cancelling until `CompensateAsync` continues it.

## Rules the engine keeps

- A definition is checked first against the limits (`invalid_definition`). A stored instance whose workflow name or version differs, that is past the definition's steps or that rests on a step the definition names otherwise is refused as `definition_mismatch`; an unknown id on resume is `unknown_instance`; a failing or cancelling instance is `not_resumable`.
- One engine call per instance at a time is the host's duty. A second call loses the compare-and-set on the stored revision and throws `WorkflowConflictException`; nothing is retried.
- The caller's cancellation propagates and nothing more is saved, so the step stays in flight and a later resume tells it so.
- A step's causation is the start's for the first step and the previous step's execution id after that. Execution ids are version 7 GUIDs in 32 lower-case hexadecimal digits, made from the engine's clock.
- Telemetry and logs carry the operation, ids and the resulting status. An input, an output or a signal payload reaches no activity, no log line and no exception message.

The engine is internal. Registration, `AddHoneyDrunkFlow<TState>()`, arrives with the rest of the slice. The runtime references `HoneyDrunk.Flow.Abstractions` and `HoneyDrunk.Kernel.Abstractions` only, never a state provider.
