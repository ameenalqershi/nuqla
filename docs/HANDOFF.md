# Handoff: closing the remaining tested gaps (2026-12-20)

Temporary file. Delete it in the last commit before merging. Read `AGENTS.md` first; its rules win over this file.
The owner writes Arabic and wants short Arabic replies. Take professional decisions yourself, within `AGENTS.md`.

## Where things stand
- Merged: #105 (30-day demo, 98 of 98 scenarios, `serve` tried) and #108 (`473cb51`). All 19 checks of #108 passed on its head `d8019d7`.
- `docs/quality/screen-scenario-audit.ar.md` is the list of gaps. Of 81 functional buttons, 55 are pressed live,
  13 only against a fake server, 1 never, 11 are switched off by release settings, 1 is not built.
- This branch, `feat/close-tested-gaps-2-20261220`, is `main` plus this file. It has no pull request yet.
- Nothing unfinished exists only on the previous machine.

## Owner's decisions
- Suspending or reactivating an account, and approving a financial reconciliation: one authorized member of staff, audited.
- Refunds, settlements, prices, categories and zones still need two people. The decision did not cover them.
- The original screens stay as they are: IDs, routes, RTL, geometry.

## Remaining, in this order
1. **PR #107** (Codex, issue 106, draft): 26 adversarial money tests. It found that reconciliations crossed cities; #108 fixed it,
   and its own comparison shows 26 of 26 passing with that fix. Its branch and claim belong to that session: do not push to it
   without a handoff. Comment or ask the owner, so that it is updated from `main` and loses the comparison that stays red on purpose.
2. **Live tests for the buttons pressed only against a fake server** (section 2 of the audit): `rider-05`, `rider-06`, `rider-19`, `rider-42`,
   `rider-56`, `captain-27`, `captain-31`, `captain-46`, `control-05`, `control-33`, `control-42`, `control-58`.
   Money and safety first: 33, 42, 58, 27, 05. Check the result from a newly opened app, not only the next screen.
   `control-36` and `control-52` export a file over HTTPS only, and the test server speaks HTTP: do not weaken that to test it.
3. **Electronic payments live** (section 3), with the sandbox provider switched on inside the tests only. `infra/apps/*.example.json` stay off.
4. **Unused operations** (section 4): a permission and city test for each that lacks one. Removing one is the owner's decision.
5. **Demo:** count zones and dispatch rules as scenarios in `DemoCoverage.cs`, then run a full build again.
6. Bring the audit up to date (its section 5 still lists work that #108 finished), open the pull request, delete this file,
   wait for every check, merge, and report to the owner with the counts.

Every defect found gets a fix and a test that fails on the old code.

## How to run
- .NET 10, Flutter 3.44.0 only, PostgreSQL (CI uses 17), Node.
- `NUQLA_TEST_POSTGRES`: a connection string whose database name ends in `_test`; the role must create and drop databases.
- Live apps: `tools/live-tests.sh` for all files, or `tools/live-tests.sh --reporter expanded test/daily_actions_test.dart`.
  Each file gets its own server and a newly created database. Examples: `staff_desk_test.dart`, `daily_actions_test.dart`.
- Backend: `dotnet test backend/tests/Nuqla.IntegrationTests --configuration Release --filter ...`
- Demo: `docs/DEMO.ar.md`. A full build took an hour on one CPU; run it in the background and rebuild nothing meanwhile.

## Learned the hard way
- Choice sheets are longer than the phone: scroll before choosing. `touchOn` already takes the last match; a `.last` finder throws when empty.
- A control app needs a new `Phone(..., again: old)` to open on another screen; `show` does not move an open one.
- `StaffScope` queries are `AsNoTracking`, and that makes a whole query untracked: check the scope first, then load the row you change.
- A check that fails twice in the same place is a defect somewhere. Two real ones were found that way.

## Claims
Continue under the same names: `nuqla-claude-reassign-20261216` (issues 11, 12, 13, 21), `nuqla-claude-captain-review-20261216` (5, 6, 8, 9, 15, 20),
`nuqla-claude-finance-20261217` (16, 17, 18), `nuqla-claude-settings-20261217` (22), `nuqla-claude-zones-20261217` (10),
`nuqla-claude-promotions-20261217` (19), `nuqla-claude-trips-20261217` (14). Check with `node tools/agent-claims.mjs list` and extend before editing a new path.
Only one session edits this branch at a time. The previous one stopped with this commit.

## Rules easy to miss
- The repository is public: no phone numbers of real people, payment details, passwords or `people.json` in commits.
- No bare `git stash`. Do not touch other sessions' branches, worktrees or uncommitted work.

## Waiting for the owner, not part of this work
A real server and APKs that point to it need a domain, a server with 4 GB of memory, Twilio, a Google Maps key, S3 storage,
and approval of prices and policies: `docs/KEYS.ar.md`. Also undecided: a history of recent destinations, screens nothing opens, and unused operations.
