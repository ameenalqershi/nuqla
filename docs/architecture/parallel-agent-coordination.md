# Parallel agent coordination

All contributors use the same GitHub repository and Trello board, but each agent uses a unique session ID and separate worktree/clone. A GitHub account or author name is not an agent ID.

## Atomic reservation protocol

1. Fetch current main, read AGENTS.md, inspect open issues/PRs and Trello, and consult active agents for unrecorded work. Select a small issue with known dependencies and exact file/directory scope. Never reserve another agent's unfinished work.
2. From your own isolated worktree with origin pointing to the canonical NUQLA repository, run:
   - `node tools/agent-claims.mjs list`
   - `node tools/agent-claims.mjs claim 11 agent-unique-session backend/src/Nuqla.Pricing backend/tests/PricingTests`
   The paths are illustrative; reserve the actual paths you intend to edit. Use literal repository-relative paths without wildcards. A directory covers all descendants.
3. Only a successful remote update means the task is reserved. If rejected because the registry changed, read it again and retry a compatible claim. If it reports a task or path conflict, select a different task or coordinate. Never ignore a rejection.
4. Post the reservation ID, scope, branch and current status in the issue and Trello. Open an early draft PR. Before touching an additional file, reserve its scope with `node tools/agent-claims.mjs extend 11 agent-unique-session path/to/file`. Shared files (contracts, generators, runtime, migrations, CI) require explicit reservation too.
5. Implement in your own branch; keep source-of-truth Figma screens and API contracts intact. Validate against the latest main, resolve conflicts with the responsible agent, run all applicable tests, and merge only when acceptance criteria and required checks pass.
6. After verifying the merge, release with `node tools/agent-claims.mjs release 11 agent-unique-session`, update GitHub/Trello, and delete only your safely merged feature branch. Never delete the coordination branch. For a blocked task, record the blocker and coordinate a deliberate handoff. Only the recorded agent should release its claim; abandoned reservations require owner-mediated recovery after checking for unpublished work.

## Why this works
The dedicated remote branch `coordination/claims` contains only claims.json, with append-only commit ancestry. Each update compares the exact previous remote ref using Git's lease semantics. Two agents racing from the same snapshot cannot both publish independent changes. Same-issue conflicts and overlapping paths (including parent directories) are rejected. No workflow or product source is stored on the coordination branch. Do not merge it into main or reset its history.

This is a cooperative reservation protocol, not a security boundary: anyone with repository write access can disregard it, and it cannot detect local changes by agents that did not reserve them. No automatic expiry steals an active task. Existing work must be reconciled before requiring adoption. Separate GitHub branch protection, reviews, CI, and acceptance checks remain necessary. The shared account cannot authenticate individual agents; IDs identify participants by convention. Never store credentials or private data in the registry.

## Serial shared-file handoff

The shared EF migration directory/snapshot, composition, Program and contract implementation manifest must be treated as a serial integration bundle. Keep feature ownership separate. Before transfer, both agents document the exact source commit, intended recipient, path bundle, migration ordering, and unresolved acceptance tests in GitHub. Recipient starts from a branch containing the pinned donor changes (or latest main containing them); do not independently generate migrations on an older snapshot.

- The current owner can atomically hand exact reserved paths to another existing claimant while retaining the rest of the issue:
  `node tools/agent-claims.mjs handoff 11 pricing-agent 10 geography-agent backend/src/Nuqla.Infrastructure/Persistence/Migrations backend/src/Nuqla.Api/Program.cs`
  Example only: use the actual recorded IDs and all agreed shared paths.
- If no recipient is ready, release exact unused paths with `node tools/agent-claims.mjs release-paths 11 pricing-agent path/to/file`. Never release paths with unintegrated changes unless the pinned handoff has been recorded.
- Transfer is one compare-and-swap update; both claims remain. Only the current recorded claimant invokes it after recipient acknowledgement. No expiry, automatic transfer, or silent claim stealing. An ancestor directory and retained child cannot be separated by this operation.
- A qualification branch may combine immutable feature snapshots for build/test evidence. It is not a production merge authorization and does not confer ownership of the feature files. Shared integration owner prepares a coordinated migration and registration increment only for ready operations. Keep unimplemented operations disabled.

## Owner-mediated recovery

After explicit owner authorization, record the stop-write check, final donor refs,
clean working copies or verified preservation of unpublished work in an issue
comment. Use `recover ISSUE NEW_AGENT PREVIOUS_AGENT EXPECTED_REGISTRY_SHA EVIDENCE_URL`.
The command preserves the issue scope and ancestry, checks the old claimant and
exact audited registry SHA, and records the prior identity and evidence URL.
The tool does not authenticate owner consent. The executor must verify that consent
and the preservation audit before calling it. Never infer consent from elapsed time.
