# Changelog

## [0.1.1] - 2026-12-13

### Changed

- First published version. No code change from 0.1.0, which did not reach the package feed.

## [0.1.0] - 2026-12-12

### Added

- `DataWorkflowState`: a durable `IWorkflowState` over HoneyDrunk.Data's Entity Framework layer, registered with `AddFlowDataProvider` and composed behind the runtime with `AddHoneyDrunkFlow<DataWorkflowState>()`. It runs the state contract every provider shares, on SQLite.
- A find is one query by key; a create is one insert that answers false when a row with that id exists (read back by key, as the package names no database driver); a save is one conditional `UPDATE` on the id and the expected revision that never loads the row first; a delete is one `DELETE` by key. A context is opened per call and nothing stays tracked.
- The status is stored as one of eight lower-case words through an explicit mapping, and the completed steps as one JSON array through an explicit mapping with fixed property names, at most 524,288 bytes in UTF-8. Stored text of an unexpected shape throws `InvalidOperationException` naming the column, never its content.
- A context configured with sensitive data logging is refused, so inputs and step outputs cannot reach logs through Entity Framework. A failed create that is not a taken id propagates with a fixed message, no entity and no database text (only the database exception's type name and codes). Stored text is read back to a depth of `FlowLimits.MaxPayloadDepth` plus 8.

### Schema

- First version of the `flow` schema: `flow.WorkflowInstance` (`Id`, `WorkflowName`, `WorkflowVersion`, `Status`, `CurrentStep`, `CurrentStepName`, `Attempt`, `IsStepInFlight`, `Code`, `InputJson`, `StepsJson`, `CorrelationId`, `CausationId`, `CreatedAt`, `ModifiedAt`, `Revision`). The SQL Server scripts ship in the package's `sql/` folder (packed from `Sql/` in the source tree): `flow.sql` creates the schema, then `flow.WorkflowInstance.sql` creates the table. Both are declarative (plain DDL batches); the host deploys each once, in that order, and carries them unchanged in a database project or runs them from a migration (a host whose database already has a `flow` schema skips the first); the script and the Entity Framework mapping change together.
- The table has a named primary key, fifteen named check constraints (formats, status words, a code for every resting status, a step name exactly until completion, a JSON object for the input, a JSON array of at most 1,048,576 bytes as stored for the steps, `ModifiedAt` not before `CreatedAt`, a revision of 1 or more), binary collations on the compared text, and a description on the table and every column. No secondary index: the only read is by `Id`.
- A SQL Server test project outside the solution deploys both scripts to a scratch database and runs the state contract and the schema checks there; a workflow runs it on pull requests.
