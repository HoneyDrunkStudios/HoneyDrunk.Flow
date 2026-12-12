# HoneyDrunk.Flow.Providers.InMemory

A thread-safe, in-memory `IWorkflowState` for tests and local development. State is held under one lock and lost with the process. Not for production composition.

Compose it behind the runtime with the `AddHoneyDrunkFlow<TState>` registration of the `HoneyDrunk.Flow` package. The host still registers Kernel's `ITelemetryActivityFactory` and an `ILogger<>`, which the engine needs and the registration does not supply:

```csharp
services.AddHoneyDrunkFlow<InMemoryWorkflowState>();
```

It enforces the same state contract as the durable provider (ADR-0024): an id is created once, a save is a compare-and-set on the revision (the instance must carry the expected revision plus one, and a save may not change the workflow name, version or creation instant), ids match exactly (ordinal, case-sensitive), and a `ModifiedAt` earlier than `CreatedAt` is stored as `CreatedAt`. The records are immutable and copy their JSON, so a caller holding an instance it passed in or got back cannot change what the store holds.

The package references `HoneyDrunk.Flow.Abstractions` only. It logs nothing and reads no clock.
