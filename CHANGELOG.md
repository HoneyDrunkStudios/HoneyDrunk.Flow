# Changelog

## [Unreleased]

## [0.1.0] - Unreleased

The first slice is in progress.

### Added

- `HoneyDrunk.Flow.Abstractions`: the workflow contracts (ADR-0024) and the contract-shape check for `IWorkflowEngine`, `IWorkflow`, `IWorkflowStep` and `ICompensation`, run by the API compatibility workflow.
- `HoneyDrunk.Flow.Providers.InMemory`: a thread-safe `IWorkflowState` for tests and local development, and the shared state contract tests every provider runs.
- `HoneyDrunk.Flow`: the in-process engine (start, run loop, wait, resume, status, retries, failure, compensation, pause and cancel), its metadata-only telemetry and logs, and the `AddHoneyDrunkFlow<TState>()` registration.
