# Changelog

## [Unreleased]

## [0.1.1] - 2026-12-13

### Changed

- Republishes the first slice with no code change. The 0.1.0 release reached the package feed for `HoneyDrunk.Flow` only, so that package's 0.1.0 has no matching `HoneyDrunk.Flow.Abstractions`. Use 0.1.1 of all four packages.

## [0.1.0] - 2026-12-12

### Added

- `HoneyDrunk.Flow.Abstractions`: the workflow contracts (ADR-0024): `IWorkflowEngine`, `IWorkflow`, `IWorkflowStep`, `ICompensation` and the provider seam `IWorkflowState`, with their records, enums, exceptions, refusal and failure codes and `FlowLimits`. It references no HoneyDrunk package. The contract-shape test freezes the first four, and the API compatibility workflow runs it.
- `HoneyDrunk.Flow`: the in-process engine (start, run loop, wait, resume, status, retries, failure, compensation, pause and cancel), its metadata-only telemetry and logs, and the `AddHoneyDrunkFlow<TState>()` registration. The step is saved in flight before it runs and again after it reports; a lost compare-and-set throws `WorkflowConflictException`.
- `HoneyDrunk.Flow.Providers.InMemory`: a thread-safe `IWorkflowState` for tests and local development, and the shared state contract tests every provider runs.
- `HoneyDrunk.Flow.Providers.Data`: a durable `IWorkflowState` over HoneyDrunk.Data's Entity Framework layer, with the SQL Server table scripts for the `flow` schema (`flow.WorkflowInstance`) and a SQL Server test lane outside the solution that deploys them. The lane's workflow is not a required check and fails when no test runs.
- A payload (an input, a step's output, a signal's payload) is a JSON object of at most 4,000 characters nested at most 32 levels, so every provider can store it.
- The solution, `global.json` (.NET SDK 11.0.100) and the shared build properties. `HoneyDrunk.Flow.Abstractions` targets `net10.0` and `net11.0`; the other packages target `net11.0`.
