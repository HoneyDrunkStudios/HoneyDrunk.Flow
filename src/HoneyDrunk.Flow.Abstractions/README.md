# HoneyDrunk.Flow.Abstractions

Contracts for HoneyDrunk workflows (ADR-0024). Downstream nodes compile against this package only.

- `IWorkflowEngine`: start an instance, resume it with a signal, pause it, cancel it, continue a compensation walk, and read where it stands.
- `IWorkflow` and `IWorkflowStep`: a definition is a class holding a name, a version and an ordered list of steps; a step reports completed, waiting or failed.
- `ICompensation`: undoes one completed step, in reverse order, when a later step fails or the instance is cancelled.
- `IWorkflowState`: the durable state a provider keeps for one instance by id, with a save that compares the revision. It is a provider seam and is outside the frozen contract shape.
- `WorkflowStart`, `WorkflowSignal`, `WorkflowSnapshot`, `StepRetry`, `StepResult`, `StepContext`, `CompensationContext`, `StepRecord`, `WorkflowInstance`, the enums `WorkflowStatus` and `StepOutcome`, the exceptions `WorkflowConflictException` and `WorkflowRefusedException`, the codes in `FlowRefusals` and `FlowCodes`, and the bounds in `FlowLimits`.

Every record refuses out-of-bounds values in its constructor with an `ArgumentException` that names the parameter and never echoes the value. An input, a step output or a signal payload is a JSON object of at most 4,000 characters that nests at most 32 levels deep (`FlowLimits.MaxPayloadDepth`; the top-level object is level 1), and the record keeps a copy. No record prints one in `ToString()`.

`WorkflowInstance.CurrentStepName` names the step at `CurrentStep` as last saved (null exactly when the instance is completed), so a status read needs no definition. A state provider saves with `TrySaveAsync(instance, expectedRevision)`: the instance carries the expected revision plus one, and the save stores it only when the stored revision is the expected one.

The host makes one engine call per instance at a time, pause and cancel included. The engine cannot tell a dead call from a live one, so a resume, pause or cancel on a `Running` instance takes it over; the call that saved last wins and the other gets `WorkflowConflictException` at its next save, after its step may have run.

This package references no package a consumer restores; its one package reference is the build-only `HoneyDrunk.Standards` analyzers every package uses. Correlation and causation travel as strings.
