# Changelog

## [0.1.1] - 2026-12-13

### Changed

- First published version. No code change from 0.1.0, which did not reach the package feed.

## [0.1.0] - 2026-12-12

### Added

- `IWorkflowEngine`, `IWorkflow`, `IWorkflowStep` and `ICompensation` (ADR-0024), with `WorkflowStart`, `WorkflowSignal`, `WorkflowSnapshot`, `StepRetry`, `StepResult`, `StepContext`, `CompensationContext`, the enums `WorkflowStatus` and `StepOutcome`, and the exceptions `WorkflowConflictException` and `WorkflowRefusedException`.
- `IWorkflowState`, `WorkflowInstance` and `StepRecord`: the durable state a provider keeps, outside the frozen contract shape. `WorkflowInstance.CurrentStepName` names the step at `CurrentStep` as last saved (null exactly when completed), so a status read needs no definition.
- An input, a step output and a signal payload are JSON objects of at most 4,000 serialized characters, so every state provider can store them (SQL Server `ISJSON` accepts objects and arrays only). They nest at most 32 levels deep (`FlowLimits.MaxPayloadDepth`), well inside the limits of SQL Server's JSON functions and of a reader's default depth.
- `FlowLimits`: the bounds each record checks in its constructor. A refusal names the parameter and never echoes the value.
- `FlowRefusals` and `FlowCodes`: the refusal and failure codes.
- Record text (`ToString()`) carries ids, names, codes and counts only, never an input, an output or a payload.
- The contract-shape test for `IWorkflowEngine`, `IWorkflow`, `IWorkflowStep` and `ICompensation`.
