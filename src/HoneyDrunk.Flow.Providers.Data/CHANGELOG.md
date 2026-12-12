# Changelog

## [0.1.0] - Unreleased

### Added

- `DataWorkflowState`: a durable `IWorkflowState` over HoneyDrunk.Data's Entity Framework layer, registered with `AddFlowDataProvider` and composed behind the runtime with `AddHoneyDrunkFlow<DataWorkflowState>()`. It runs the state contract every provider shares, on SQLite.
- A find is one query by key; a create is one insert whose unique-key violation answers false; a save is one conditional `UPDATE` on the id and the expected revision that never loads the row first; a delete is one `DELETE` by key. A context is opened per call and nothing stays tracked.
- The status is stored as one of eight lower-case words through an explicit mapping, and the completed steps as one JSON array through an explicit mapping with fixed property names, at most 524,288 bytes in UTF-8. Stored text of an unexpected shape throws `InvalidOperationException` naming the column, never its content.
- A context configured with sensitive data logging is refused, so inputs and step outputs cannot reach logs through Entity Framework. A failed create that is not a taken id propagates with a fixed message, no entity and no database text (only the database exception's type name and codes). Stored text is read back to a depth of `FlowLimits.MaxPayloadDepth` plus 8.

### Schema

- First version of the `flow` schema: `flow.WorkflowInstance` (`Id`, `WorkflowName`, `WorkflowVersion`, `Status`, `CurrentStep`, `CurrentStepName`, `Attempt`, `IsStepInFlight`, `Code`, `InputJson`, `StepsJson`, `CorrelationId`, `CausationId`, `CreatedAt`, `ModifiedAt`, `Revision`). The SQL Server table script ships in the package's `sql/` folder (packed from `Sql/` in the source tree); the host deploys it.
