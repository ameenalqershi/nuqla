# Engineering takeover checkpoint

## Source and custody

- Integration branch: `integration/owner-takeover` ([PR #62](https://github.com/ameenalqershi/nuqla/pull/62)). Its starting main was `f5865e4` (session QA #51 and deployment health gate #58 already merged). Reconciled main: `1769ae3` (recovery #63 and coordination #64 merged).
- Approved shared baseline: `5865f5d1dd1d81c5815fa78c1687c634df56b478`. Preserve existing migration files. The baseline adds ten ordered migrations through CaptainOnboardingStorage and updates the EF snapshot. Keep the later TRP, DSP and ID-02 schema slices serialized.
- Inspected GitHub open issues and PRs, Trello's 32 work cards, remote refs, local worktrees and the VPS NUQLA checkouts. Private verified VPS backup: `/root/nuqla-takeover-backup.VZChZ5`. It preserves Git refs from 27 checkouts and the tracked, staged and nonignored untracked changes found in the foundation, runtime and SAF checkouts. Retain the original checkouts and branches while their final status is reconciled.
- [Stop-write and final source request](https://github.com/ameenalqershi/nuqla/issues/1#issuecomment-7715741579). Recheck remote refs and donor working copies before transferring any previous reservation. Use the recorded owner-mediated protocol and the new takeover identity. The #32 documentation reservation was acquired at `0084c01`.

## Merged and verified

| Increment | Main commit | Evidence |
| --- | --- | --- |
| Architecture boundaries #50 | `2e34cdc` | [Post-merge CI and acceptance](https://github.com/ameenalqershi/nuqla/issues/1#issuecomment-7683818309) |
| Session QA #51 and deployment health gate #58 | `1df6a5b`, `f5865e4` | [Main CI](https://github.com/ameenalqershi/nuqla/actions/runs/49401137861). QA and production release acceptance remain open. |
| Profile validation #57 | `6d39595` | Separate implementation review. [PR CI](https://github.com/ameenalqershi/nuqla/actions/runs/49401382085/job/152051849013): 3,866 unit + 58 integration-project cases, zero skipped or failed. [Post-merge CI](https://github.com/ameenalqershi/nuqla/actions/runs/49406952785) passed. CUS-01 remains open. |
| Saved-place validation #56 | `742dcc3` | Separate implementation review. [PR CI](https://github.com/ameenalqershi/nuqla/actions/runs/49401117129) and [post-merge CI](https://github.com/ameenalqershi/nuqla/actions/runs/49407138880) passed. CUS-02 remains open. |

Local qualification `3219254` passed 3,997 unit + 499 integration-project tests with required PostgreSQL 17 and zero failures/skips. After the saved-place merge, [PR #62 CI](https://github.com/ameenalqershi/nuqla/actions/runs/49407362276/job/152073055114) passed 4,011 unit + 500 integration-project tests with required PostgreSQL 17 and zero failures/skips. Three Flutter targets and design/contract checks passed. The serial migration test proved upgrade, repeat upgrade, rollback and re-upgrade on a disposable database while comparing historical rows and migration IDs. The local default host passed the seven health-gate tests and an actual loopback smoke, with unauthenticated pricing returning 401 and unselected fare quotes returning 404.

## Current takeover qualification

`cfb8899` integrates the preserved CAP-01, DSP-01, TRP-01, ENG-02, SAF-01,
ID-02 and REL-01 donors into PR #62. On PostgreSQL 17, the final solution run
passed **4,032 unit + 512 integration-project tests**, zero failed or skipped.
Evidence is retained at `/workspace/qa01-results/takeover-final` and its adjacent
log. The original 188-screen guard, 188-operation/232-schema contract check,
screen audit and four atomic reservation tests also passed locally.

Owner-mediated recovery is now implemented and tested in `tools/agent-claims.mjs`
(`2052895`). It preserves prior owners, scopes and registry ancestry and rejects
stale heads/identities and missing evidence. Claims #5, #12, #31 and #11 were
recovered using the new `nuqla-owner-takeover-01` identity, following clean donor
checks and the prior preservation audit. Evidence:
[#1](https://github.com/ameenalqershi/nuqla/issues/1#issuecomment-7715963453),
[#11](https://github.com/ameenalqershi/nuqla/issues/11#issuecomment-7716073678).
No historical identity was reused and no donor checkout was reset or deleted.

Resolved qualification defects:

- Quote the reserved PostgreSQL `"authorization"` schema in the locking query;
  existing scope, revocation and transaction integration tests now pass.
- Dispatch rejection advances the offer version. Verify stale version returns
  412 and current rejected version returns 409; preserve all race/rollback tests.
- The first pricing storage test previously left a fixed polygon in the shared
  database, making reruns fail with a legitimate overlap rejection. It now uses
  an owned disposable database with cleanup, like the adjacent test. The final
  complete run reused the previously populated test server and passed.
- Recovery now reads `foundation.__ef_migrations`, not EF's default table.
  Two real PostgreSQL tests passed with zero skips, including a quiescent
  application-migrated database whose table names, row counts and canonical row
  digests were compared before and after restore. Existing target contents and
  foreign-key enforcement are also tested. Seven health-gate tests passed.
  Evidence: `/workspace/qa01-results/recovery-real.log`. This remains a test
  recovery drill, not production backup/RPO/RTO qualification.
  Repeated successfully after the ID-02 serial migration: two cases, zero skips
  (`/workspace/qa01-results/scope-recovery.log`).

Recovery is extracted from the broad integration candidate into
[PR #63](https://github.com/ameenalqershi/nuqla/pull/63), head `ed2b947`, from
latest main `742dcc3`. It preserves donor `cf9d45f` and adds the verified repair.
Merged as `0be3cae`; all post-merge workflows passed, including [NUQLA CI](https://github.com/ameenalqershi/nuqla/actions/runs/49655720250). #60 was closed as superseded with its donor branch retained. Coordination recovery was separately merged through #64 as `1769ae3`; all post-merge workflows passed, including [NUQLA CI](https://github.com/ameenalqershi/nuqla/actions/runs/49657885210).

## Resume in dependency order

1. Verify #64 post-merge checks. Keep #31 open for production release requirements.
2. Keep PR #62 in review until the original Control pricing journey is bound
   and qualified, or extract its activation into a separate reviewed increment.
   Its backend route and serial migrations are qualified; live binding on the
   original pricing screens is outstanding. Review latest CI at the exact head.
3. ID-02 SQL blocker is fixed, but grant administration, independent approval
   and audit remain prerequisites for dependent production activation. Serialized
   TRP/DSP migrations and composition remain. Shared reservation #21 was recovered
   after clean VPS donor checks with evidence in issue #21 comment 7751141146.
   `a752b52` adds ResourceAuthorizationStorage after CaptainOnboardingStorage.
   Seven targeted PostgreSQL cases and the complete solution (4,032 unit +513
   integration-project cases, zero failed/skipped) passed. Logs are in
   `/workspace/qa01-results/scope-migration` and `scope-full`.
   A subsequent security regression proved that future-created persisted sessions
   were accepted by resource authorization. Added the missing CreatedAt check;
   all seven targeted authorization/serial-migration cases passed after the fix.
   Red/green logs are `/workspace/qa01-results/scope-future-red.log` and
   `scope-future-green.log`. Latest-head CI must be checked after pushing.
   Do not infer schema/activation readiness
   from passing isolated feature tests.
4. Connect actual captain review and private document sources, then dispatch,
   booking, trip transitions and cash settlement. Preserve all original Figma
   screens. Paid provider and wallet behavior requires the product scope and
   provider decisions described below.
5. Complete end-to-end journeys on original rider, captain and control apps,
   including device and accessibility verification. Qualify Redis, provider
   sandbox, production backup/restore, telemetry, deployment and rollout.

## Release evidence and external decisions

At this audit Trello had 128 acceptance checkboxes in card descriptions and zero marked as verified. Those unchecked boxes include previous delivered work, so they cannot be used as an estimate of implementation progress. Use item-level evidence before updating them. The published production contract manifest has 16 of 188 operations (8.5% API coverage); the candidate has 17. API coverage, design preservation and CI success are separate from launch acceptance.

The approved operating scope in `docs/architecture/operating-scope.md` is Yemen, YER, cash and Google Maps. The same decision defers electronic wallets and payment providers until selection. Full launch acceptance needs an explicit decision on that scope, approved fare and category rules, document/refusal and retention policy, and authorized sandbox or production configuration for SMS, Maps, private storage, push and any selected payments provider. Keep credentials in the deployment secret store. Record which flows are accepted and which stay disabled in the relevant issue and Trello card.
