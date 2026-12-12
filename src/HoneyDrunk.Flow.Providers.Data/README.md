# HoneyDrunk.Flow.Providers.Data

A durable `IWorkflowState` over HoneyDrunk.Data's Entity Framework layer. Workflow instances survive a restart and are shared by every host that uses the same database. It gives the same answers as `HoneyDrunk.Flow.Providers.InMemory`: one shared contract test suite runs against both.

The package holds no database driver. The host chooses the database:

```csharp
services.AddFlowDataProvider(options => options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
services.AddHoneyDrunkFlow<DataWorkflowState>();
```

The two calls work in either order, and calling `AddFlowDataProvider` again changes nothing. `IWorkflowState` still resolves to the runtime's wrapper (unless the host registered its own `IWorkflowState` first); this package registers only the provider behind it, as a singleton. The context and the entities are internal, so instances leave the package only through `IWorkflowState`.

## The table

One table in a schema of its own, `flow`: `flow.WorkflowInstance`, one row per instance (ADR-0024).

| Column | Holds |
|---|---|
| `Id` | The host's instance id (the primary key) |
| `WorkflowName`, `WorkflowVersion` | The definition the instance was started under |
| `Status` | `running`, `waiting`, `paused`, `failing`, `cancelling`, `completed`, `failed` or `cancelled` |
| `CurrentStep`, `CurrentStepName`, `Attempt`, `IsStepInFlight`, `Code` | Where the instance stands |
| `InputJson` | The start's input, a JSON object, or null |
| `StepsJson` | The completed steps in order: name, execution id, output, completed and compensated instants |
| `CorrelationId`, `CausationId` | The start's identities |
| `CreatedAt`, `ModifiedAt` | UTC instants; `ModifiedAt` is held at `CreatedAt` when a clock ran backward |
| `Revision` | 1 on create, plus 1 on every save: the compare-and-set |

The package ships no migrations. `Database.EnsureCreated()` is for tests only. The SQL Server scripts ship in the package's `sql/` folder (packed from `Sql/` in this repository's source; nothing is added to your build). **The host deploys them**: both scripts are declarative (plain DDL batches, no `IF`, `EXEC` or dynamic SQL). Deploy each once, in this order, and carry them unchanged in a database project or run them from a migration.

1. `sql/flow.sql` creates the schema `flow`. A host whose database already has a `flow` schema skips this file.
2. `sql/flow.WorkflowInstance.sql` creates the table with its named key, the fifteen named check constraints, the binary collations and a description on the table and every column.

Each file is a series of batches separated by `GO`. The Entity Framework model is provider-neutral and leaves the constraints, collations and descriptions to the script, so the script and the mapping change together: a change to one is a change to the other. The table's one row sentence, history (none), growth (one row per started instance, until the host deletes it) and data classification (the host's; Restricted until the host states a lower tier) are in its description.

## What it guarantees

- **One call, one statement.** A find is one query by key. A create is one insert; a refused insert is followed by one read by key on a fresh context. A save is one `UPDATE ... WHERE Id = @id AND Revision = @expected AND WorkflowName = @name AND WorkflowVersion = @version AND CreatedAt = @created` that sets every mutable column and never loads the row first; it answers whether a row changed, and when none did it reads the row back by key, to tell a changed name, version or creation instant (an `ArgumentException`) from a lost revision (`false`). A delete is one `DELETE` by key. A context is opened per call, nothing stays tracked, and every query is untracked.
- **Taken ids and lost races answer false.** A create whose insert is refused answers `false` when the row with that id exists (it is read back by key, so the check is the same on every database); any other failure propagates, as a `DbUpdateException` that carries no entity. A save whose revision is no longer stored answers `false`. A save that changes the workflow name, the workflow version or the creation instant throws `ArgumentException`, as the in-memory provider does.
- **Explicit encodings.** The status is stored through an explicit mapping of the eight words, and the completed steps through an explicit JSON mapping with fixed property names, so a rename in code cannot change stored data. An output is stored as the JSON object itself; instants are round-trip ISO 8601 in UTC. Stored text that is not the expected shape throws `InvalidOperationException` naming the column and never repeating the content. The steps text is bounded at 524,288 bytes in UTF-8.
- **No payload in logs or exceptions.** The package has no logger and starts no activity (the runtime wraps it). A context configured with `EnableSensitiveDataLogging` is refused with `InvalidOperationException`, because Entity Framework would then write inputs and step outputs into logs. No message it makes carries an input or an output.

## With a retrying execution strategy

With `EnableRetryOnFailure`, a statement whose first attempt committed but whose acknowledgement was lost is run again. A create answers `false` in that case although this caller wrote the row: a refused insert answers `false` whenever a row with that id exists, because this package names no database driver and so cannot tell a key violation from another refusal while the row is there. The engine then returns that instance's snapshot without running it, and a later resume runs it. A save whose first attempt committed answers `false` the same way, and the caller sees a `WorkflowConflictException`; the stored state is the saved one. Both follow from the one-call-per-instance duty and lose no data. A refused create with no row stored propagates as a `DbUpdateException` with a fixed message and no entity; its inner exception names the database exception's type and error code, never its text, which can quote a value.

## Notes for hosts

- **One engine call per instance at a time is the host's duty**, pause and cancel included. The engine cannot tell a dead call from a live one, so a resume, pause or cancel on a `Running` instance takes it over; the call that saved last wins and the other throws `WorkflowConflictException` at its next save, after its step may have run.
- `AddFlowDataProvider` registers the context through `AddHoneyDrunkDataEntityFramework`, with HoneyDrunk.Data's correlation interceptor off. It never takes HoneyDrunk.Data's non-generic `IUnitOfWork` or `IUnitOfWorkFactory`: those stay with the host's own context, whichever is registered first.
- An id outside the instance-id grammar is answered (`null` or `false`) without a query, so SQL Server's comparison, which ignores trailing spaces even under a binary collation, can never match it to a different stored id.
- There is no list query: an instance is read by id only.

## Tests

`dotnet test HoneyDrunk.Flow.slnx -c Release` runs the shared state contract against this provider on SQLite and needs no database.

`tests/HoneyDrunk.Flow.Providers.Data.SqlServerTests` is outside the solution. It deploys the two shipped scripts to a new scratch database on a SQL Server you name, runs the same contract there and the shared engine scenario (the real runtime over the deployed table), and checks the deployed table against the mapping (columns, types, lengths, nullability), the descriptions, the constraint names and the checks (each refused row names its constraint). Create a LocalDB instance, name it and run:

```
sqllocaldb create FlowProviderTests -s
set HONEYDRUNK_FLOW_TEST_SQLSERVER=Server=(localdb)\FlowProviderTests;Integrated Security=true;Encrypt=false
dotnet test tests/HoneyDrunk.Flow.Providers.Data.SqlServerTests -c Release -- RunConfiguration.TreatNoTestsAsError=true
```

The connection string must name no database: each test creates its own and drops it. The `SQL Server (Data provider)` workflow runs this lane on pull requests that touch the provider. The trailing `-- RunConfiguration.TreatNoTestsAsError=true` makes a run that discovers no test fail instead of passing; the workflow uses it too.
