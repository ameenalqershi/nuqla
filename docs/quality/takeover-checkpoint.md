# Engineering takeover checkpoint

## Source and custody

- Integration branch: `integration/owner-takeover` ([PR #62](https://github.com/ameenalqershi/nuqla/pull/62)). Its starting main was `f5865e4` (session QA #51 and deployment health gate #58 already merged). Reconciled main: `742dcc3`.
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

Separate qualification `50fbc6b` combines current CAP-01, DSP-01, TRP-01, ENG-02 and SAF-01 donors without additional default-host or migration changes. PostgreSQL run: 4,025 unit and 509 integration-project tests passed, one integration failure, zero skipped. Dispatch acceptance sends stale offer version 1 after rejection advanced it to version 2. The participant correctly returns 412 before checking availability. [DSP-01 diagnosis](https://github.com/ameenalqershi/nuqla/issues/12#issuecomment-7715914199) records the two required assertions and preservation of the concurrency/rollback checks. Keep this pin in the qualification branch.

## Resume in dependency order

1. Keep PR #62 in review until the original Control pricing journey is bound and qualified, or extract its activation into a separate reviewed increment. Its backend route and serial migrations are qualified. The required live binding on the original pricing screens is outstanding.
2. ID-02 #61 exact `b4c92fb` has a PostgreSQL blocker: quote the reserved `authorization` schema in the raw locking query, then rerun existing exact-scope, revocation and transaction tests. [Failure and handoff record](https://github.com/ameenalqershi/nuqla/issues/5#issuecomment-7715786206). Complete grant administration, independent approval and audit before dependent activation.
3. Compare exact outstanding donors, including CAP-01 `62196b0`, DSP-01 `e7cab94`, TRP-01 `9567ec6`, SAF-01 `a30dcfb`, ENG-02 `4163aa7`, REL-01 recovery `cf9d45f`, and default-host qualification PR #55. In recovery PR #60, the new script reads the default EF history table and its test fabricates that table. The application uses `foundation.__ef_migrations`. Qualify the drill against a database migrated by NUQLA before merging. Keep scoped authorization and assigned-trip facts authoritative across modules.
4. Connect actual captain review and private document sources, then dispatch, booking, trip transitions and cash settlement. Preserve all original Figma screens. Paid provider and wallet behavior requires the product scope and provider decisions described below.
5. Complete end-to-end journeys on original rider, captain and control applications, including device and accessibility verification. Qualify Redis, provider sandbox, production backup and restore, telemetry, deployment and rollout.

## Release evidence and external decisions

At this audit Trello had 128 acceptance checkboxes in card descriptions and zero marked as verified. Those unchecked boxes include previous delivered work, so they cannot be used as an estimate of implementation progress. Use item-level evidence before updating them. The published production contract manifest has 16 of 188 operations (8.5% API coverage); the candidate has 17. API coverage, design preservation and CI success are separate from launch acceptance.

The approved operating scope in `docs/architecture/operating-scope.md` is Yemen, YER, cash and Google Maps. The same decision defers electronic wallets and payment providers until selection. Full launch acceptance needs an explicit decision on that scope, approved fare and category rules, document/refusal and retention policy, and authorized sandbox or production configuration for SMS, Maps, private storage, push and any selected payments provider. Keep credentials in the deployment secret store. Record which flows are accepted and which stay disabled in the relevant issue and Trello card.
