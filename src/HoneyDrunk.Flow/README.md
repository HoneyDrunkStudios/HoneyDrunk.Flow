# HoneyDrunk.Flow

The in-process workflow engine behind the Flow contracts (ADR-0024). A host hands it a workflow definition, a class that implements `IWorkflow`, and the engine runs the definition's steps in order. It saves the instance before every step, marked in flight, and again after it reports, so a process that exits mid-run leaves the instance where a later call can find it.

This first slice runs the path where every step completes or asks to wait:

| Call | What it does |
|---|---|
| `StartAsync` | Creates the instance at step 0 and runs steps until one waits or the last completes. An id that exists is not started again: its snapshot is returned. |
| `ResumeAsync` | Runs the waiting, paused or running step again with the host's signal, then the steps after it. A step the engine left in flight is told it was interrupted. A completed, failed or cancelled instance is returned unchanged. |
| `GetStatusAsync` | Returns the snapshot of an instance, or null. It needs no definition: the instance records the name of the step it rests on. |

Retries, failure, compensation, pause and cancel are built next in this slice; until then `PauseAsync`, `CancelAsync` and `CompensateAsync` throw `NotImplementedException`, and so does a step that fails or throws.

## Rules the engine keeps

- A definition is checked first against the limits (`invalid_definition`). A stored instance whose workflow name or version differs, that is past the definition's steps or that rests on a step the definition names otherwise is refused as `definition_mismatch`; an unknown id on resume is `unknown_instance`; a failing or cancelling instance is `not_resumable`.
- One engine call per instance at a time is the host's duty. A second call loses the compare-and-set on the stored revision and throws `WorkflowConflictException`; nothing is retried.
- The caller's cancellation propagates and nothing more is saved, so the step stays in flight and a later resume tells it so.
- A step's causation is the start's for the first step and the previous step's execution id after that. Execution ids are version 7 GUIDs in 32 lower-case hexadecimal digits, made from the engine's clock.
- Telemetry and logs carry the operation, ids and the resulting status. An input, an output or a signal payload reaches no activity, no log line and no exception message.

The engine is internal. Registration, `AddHoneyDrunkFlow<TState>()`, arrives with the rest of the slice. The runtime references `HoneyDrunk.Flow.Abstractions` and `HoneyDrunk.Kernel.Abstractions` only, never a state provider.
