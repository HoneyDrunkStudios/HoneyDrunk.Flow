# Changelog

## [0.1.1] - 2026-12-13

### Changed

- Republished with no code change. 0.1.0 of this package reached the package feed without a matching `HoneyDrunk.Flow.Abstractions` 0.1.0 and cannot be restored; use 0.1.1.

## [0.1.0] - 2026-12-12

### Added

- The in-process engine's start, run loop, wait, resume and status for steps that complete or ask to wait. The step is saved in flight before it runs and again after it reports; a lost compare-and-set throws `WorkflowConflictException`.
- Definition checks (`invalid_definition`, `definition_mismatch`) and the refusals `unknown_instance` and `not_resumable`.
- Retries per engine call (`StepRetry`, the delay waited on the engine's `TimeProvider`; the caller's cancellation is checked before every execution), the failure path (`failing`, then `failed`), the compensation walk in reverse order, and `PauseAsync`, `CancelAsync` and `CompensateAsync`; the refusal `not_pausable`. A completed step the definition names otherwise at its position is a `definition_mismatch`.
- A step that has reported (completed, waiting, or failed with its retries used) is saved even when the caller's token is cancelled, and the call then throws `OperationCanceledException`; `CancelAsync` on a cancelling instance continues its compensation walk and keeps the first reason code.
- `AddHoneyDrunkFlow<TState>()`: registers the state provider, a scoped observing `IWorkflowState`, a scoped `IWorkflowEngine` and `TimeProvider.System` (unless the host registered a clock). A second call changes nothing.
- Metadata-only telemetry through Kernel's `ITelemetryActivityFactory`: the activities `flow.workflow` (per engine call), `flow.step` (per execution), `flow.compensation` and `flow.state`, with a fixed tag list and the outcomes `success`, `error` and `cancelled`.
- Debug log lines per engine call on every exit path, per step execution and per compensation, and warnings for a step that fails its retry budget and a compensation that throws, by exception type name only.
