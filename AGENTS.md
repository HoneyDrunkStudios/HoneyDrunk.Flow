# HoneyDrunk.Flow agent instructions

HoneyDrunk.Flow is the workflow node of the Grid (ADR-0024): an in-process engine that runs a definition's steps in order, saves the instance before and after every step, rests when a step waits, resumes on the host's signal, retries and compensates. Read [README.md](README.md) and each package's README before editing; they describe what the code does now. Version 0.1.1 (the first slice; 0.1.0 reached the package feed for `HoneyDrunk.Flow` only and is not to be used) is not published until the owner cuts a release; an open PR is not merged behavior.

This repository is public and names no consumer. Nothing written here (code, tests, documents, changelogs, commit messages, pull requests) names a project, service or decision record outside it. ADR-0024 is the only decision record cited. Test data and examples use neutral workflows (`order-fulfilment`, steps `reserve`, `charge` and `ship`, instance id `order:42`).

Read the [shared engineering conventions](https://github.com/HoneyDrunkStudios/HoneyDrunk.Standards/blob/main/HoneyDrunk.Standards/docs/CONVENTIONS.md) and this repository's owning documentation before editing. Apply the parts relevant to this stack; preserve existing public contracts, dependency direction and repository-specific behavior. Verify shared capabilities in current code before reusing them; a catalog entry is not an implemented integration.

## Solution and packages

`HoneyDrunk.Flow.slnx` holds four packages under `src/` and their tests under `tests/`:

| Package | Rule |
|---|---|
| `HoneyDrunk.Flow.Abstractions` | The contracts. References no package a consumer restores; its one package reference is the build-only `HoneyDrunk.Standards` analyzers every package uses. Its surfaces (`IWorkflowEngine`, `IWorkflow`, `IWorkflowStep`, `ICompensation`, with the records and enums their members name) are frozen by the contract-shape test; a change needs a version bump. `IWorkflowState`, `WorkflowInstance` and `StepRecord` are a provider seam outside the frozen shape |
| `HoneyDrunk.Flow` | The runtime. References `HoneyDrunk.Flow.Abstractions` and `HoneyDrunk.Kernel.Abstractions`, and no other package besides the build-only `HoneyDrunk.Standards` analyzers every package uses |
| `HoneyDrunk.Flow.Providers.InMemory` | Test and local-development state. References Abstractions only, plus the build-only `HoneyDrunk.Standards` analyzers every package uses |
| `HoneyDrunk.Flow.Providers.Data` | Durable state. References Abstractions and `HoneyDrunk.Data.EntityFramework` (with EF Core), plus the build-only `HoneyDrunk.Standards` analyzers every package uses; no database driver |

The dependency table is binding. Providers reference Abstractions and, for Data, HoneyDrunk.Data. They never reference the runtime or a database driver. Downstream nodes reference `HoneyDrunk.Flow.Abstractions` only. The two providers compile `src/Shared/WorkflowStateRules.cs` into their own assemblies instead of exposing a public helper, and both run `tests/Shared/WorkflowStateContract.cs`.

The frozen contract shape is the file `api/HoneyDrunk.Flow.Abstractions.contract-shape.txt`. Do not edit it by hand and do not change a frozen surface in an ordinary change; the contract-shape test regenerates it only when `Version` has risen.

Every package directory keeps a `README.md` and a `CHANGELOG.md`. Every public member has XML documentation; Release builds have 0 warnings and add no analyzer suppression.

## Build and test

```bash
dotnet test HoneyDrunk.Flow.slnx -c Release
dotnet pack HoneyDrunk.Flow.slnx -c Release -o artifacts
```

`dotnet test` runs the contracts and the contract-shape test, the Kernel canary project, the runtime, the in-memory provider and the Data provider on SQLite. It needs no database. `dotnet pack` produces four `.nupkg` and four `.snupkg` files; never commit build output.

### SQL Server lane

The SQL Server tests are not in the solution. They deploy the two shipped scripts (source folder `src/HoneyDrunk.Flow.Providers.Data/Sql/`, packed into the package's `sql/` folder) to a new database on the server named by `HONEYDRUNK_FLOW_TEST_SQLSERVER` (a connection string with no database), run the shared state contract and the schema checks, and drop the database. The full command, with its zero-tests flag, is in the "Tests" section of the [Data provider README](src/HoneyDrunk.Flow.Providers.Data/README.md).

The `SQL Server (Data provider)` workflow runs them on pull requests that touch the provider; it is not a required check, and it fails when no test runs. Run the lane when you change the Data provider, the runtime (the lane runs the engine scenario over the deployed table), the shared rules or the scripts, and report the result; do not describe it as run when it was not.

## Invariants to keep

- No payload in a log, an activity, a telemetry tag or an exception message the node writes. An instance's input, a step's output and a signal's payload are payloads. Names, ids, codes, counts, outcomes and exception type names may appear. A record's `ToString()` never prints a payload.
- A payload is a JSON object within the bounds in `FlowLimits`; a scalar or an array is refused, so every provider can store it.
- One engine call per instance at a time is the host's duty, pause and cancel included. The engine holds no lock and no lease and cannot tell a dead call from a live one, so a resume, pause or cancel on a `Running` instance takes it over. When two calls overlap, the call that saved last wins and the other throws `WorkflowConflictException` at its next save, after its step may have run. The engine retries nothing on that conflict.
- A save is a compare-and-set: the instance carries the expected revision plus one. A step is saved in flight before it runs, so a process that exits mid-step leaves an interrupted step the next resume reports through `StepContext.WasInterrupted`.
- `WorkflowInstance.CurrentStepName` names the step at `CurrentStep` as last saved. A stored instance whose workflow name or version differs, that is past the definition's steps, whose current step or whose completed step records name another step than the definition does, is refused as `definition_mismatch`.
- An argument error (a null, a malformed instance id or reason code) is thrown before any activity opens and logs nothing.
- Downstream nodes see Abstractions only. The first slice has no agent step, no Operator composition, no message step and no list query; do not add them as part of an ordinary change.
- The shipped table scripts and the Entity Framework mapping describe the same schema; a change to one changes the other and the schema checks. The scripts are the host's to deploy, and the package ships no migrations.
- Every `catch (Exception x)` has a `when` filter, and filtering loops use `Where` and `Select`.
- The publish workflow lists all four package IDs in its three package lists (`release-nuget-packages`, `expected-packages` and `nuget-packages`). Do not push a tag, change trusted publishing or touch a ruleset as part of an ordinary change; tags, releases and merges are the owner's.

Work within the selected request. Preserve unrelated changes and use a separate worktree when needed. Review the final diff, use Conventional Commits and ready-for-review PRs with exactly one accurate `Authorship:` line and a `Request:` line in the pull request body; include the authorship in commit trailers. Run meaningful checks for the affected behavior and report the reviewed/tested revision, failures and unrun checks. Do not fabricate build commands, benchmark results, analysis coverage or deployment readiness, and do not describe an unrun suite as passing. Preserve required checks and inspect actual latest-head Sonar new-code findings where analysis applies; do not suppress findings or weaken gates to obtain a pass. Legacy Grid Review is retired; do not restore its workers, queues or bypass labels. A configured replacement reviewer is not evidence of a completed review or enforcing merge check.

For documentation changes, validate Markdown links and tracked paths, check that every type, method and limit a document names exists as written, and run `git diff --check`.

## Code Review Rules

Apply the [shared review criteria](https://github.com/HoneyDrunkStudios/HoneyDrunk.Standards/blob/main/HoneyDrunk.Standards/docs/CONVENTIONS.md#code-review) to changed behavior, using the repository boundaries above. Report actionable findings with the failing path, concrete impact and a small corrective action; disclose unavailable evidence. These rules grant no cross-repository access or merge authority.

- Review against the selected responsibility and the tracked files. Check dependency direction (the package table above) and that the frozen contracts did not change without a version bump.
- Trace trust and tenant boundaries, failure, retry and cancellation, and bounded work for the behavior added. Keep product policy with its selected owner: this node runs steps and keeps coordination state, it does not decide what a host's steps do.
- Require tests that fit the change: the shared state contract for any provider change, the SQL Server lane for Data provider changes, and a payload-leak check for anything that logs or tags.
