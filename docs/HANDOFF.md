# Handoff: demo data (PR #105)

For the next Claude Code session. Read `AGENTS.md` first, then this file. Delete this file in the last commit before merging.
Answer the owner in Arabic, briefly, and take professional decisions without asking unless one is truly theirs.

## The task
The owner asked for a large amount of demo data in the backend that simulates every scenario of the system.
Everything is on branch `feat/demo-data-20261219`, PR #105. How it works and how to run it: `docs/DEMO.ar.md`.
The code is in `backend/tests/Nuqla.LiveHost/Demo/`; `DemoCoverage.cs` lists the 98 scenarios that must be present.

## Done
- The generator, `tools/demo.sh`, the guide, and a two-day demo in the `live` job of CI.
- A 30-day build (60 captains, 260 riders, 90 trips a day) took 61 minutes on 1 CPU: 164,471 requests, 2,100 trips,
  99 MB, 97 of 98 scenarios. The missing one was a mistake in the check, since corrected.
- `serve` was tried on that database: owner sign-in, the control lists, and a rider's booking that a demo captain
  accepted, drove and was paid for.
- Product defects the demo found, fixed in this PR with tests:
  1. Fare quotes counted captains outside the dispatch radius.
  2. `invitation.reward` was missing from the listed settings.
  3. Changing a category's requirements left its vehicles approved for old rules and impossible to review again.

## Verification of the last commit (40d79fc)
- The 123 fleet and captain onboarding integration tests passed locally.
- The ten-day demo exited 0 with no unexpected refusal, and the vehicles of the changed category were approved again.
- See the PR for the state of the remote checks.

## Remaining
1. Build the full demo with the final code: `tools/demo.sh build`. It must exit 0 with 98 of 98 scenarios. The earlier full
   build was made before fix 3 and is not the final evidence. Run it in the background; do not rebuild the project meanwhile.
2. Try `tools/demo.sh serve` on it: sign in, open the control lists, book a trip and see it paid.
3. Put the counts of `report.md` in the PR, wait for every check, and merge.
4. Tell the owner the result, with the counts.

## Good to know
- PostgreSQL is needed locally (CI uses 17). The connection string goes in `NUQLA_DEMO_POSTGRES`, database name ending in
  `_demo`; that database is dropped and recreated. The role must be able to create databases.
- .NET 10 for the backend; Flutter 3.44.0 only for the apps.
- A staff authenticator code is accepted once, so wait for the next one between sign-ins.
- Refusals marked "(then handled)" are expected: the last near car was taken, or a wallet company was stopped.
- Path claims continue under the same names: `nuqla-claude-reassign-20261216` (issues 11, 12, 13, 21),
  `nuqla-claude-captain-review-20261216` (5, 6, 8, 9, 15, 20), `nuqla-claude-settings-20261217` (22). Check with
  `node tools/agent-claims.mjs list`. The earlier session stops editing this branch after this handoff.
- The repository is public: no phone numbers, payment details, passwords or `people.json` in commits.

## Waiting for the owner (not part of this PR)
Installing the backend on a real server and building APKs that point to it needs: a domain, a server with 4 GB of memory,
Twilio, a Google Maps key, S3 storage, and the owner's approval of prices and policies. See `docs/KEYS.ar.md`.
