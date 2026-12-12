# Changelog

## [0.1.0] - Unreleased

### Added

- The in-process engine's start, run loop, wait, resume and status for steps that complete or ask to wait. The step is saved in flight before it runs and again after it reports; a lost compare-and-set throws `WorkflowConflictException`.
- Definition checks (`invalid_definition`, `definition_mismatch`) and the refusals `unknown_instance` and `not_resumable`.
- One `flow.workflow` activity and one debug log line per engine call, carrying the operation, the instance id and the resulting status only.
