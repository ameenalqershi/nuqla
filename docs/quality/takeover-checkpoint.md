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

The source tree at `5086164` is identical to local qualification `3219254`: .NET 10, required PostgreSQL 17 on a disposable database, 3,997 unit + 499 integration-project tests, zero failures/skips. Original-design, contract and screen audit passed. The subsequent main merge adds saved-place validation. See GitHub Actions for that updated tree and the post-merge main checks.

## Resume in dependency order

1. Review the integration PR and qualify the exact updated tree, migration upgrade/rollback, production route change (`listPricing` only), and applicable original application behavior. The branch is still an integration candidate. Keep later default-host activation separate.
2. ID-02 #61 exact `b4c92fb` has a PostgreSQL blocker: quote the reserved `authorization` schema in the raw locking query, then rerun existing exact-scope, revocation and transaction tests. [Failure and handoff record](https://github.com/ameenalqershi/nuqla/issues/5#issuecomment-7715786206). Complete grant administration, independent approval and audit before dependent activation.
3. Compare exact outstanding donors, including CAP-01 `62196b0`, DSP-01 `e7cab94`, TRP-01 `9567ec6`, SAF-01 `a30dcfb`, ENG-02 `4163aa7`, REL-01 recovery `cf9d45f`, and default-host qualification PR #55. In recovery PR #60, the new script reads the default EF history table and its test fabricates that table. The application uses `foundation.__ef_migrations`. Qualify the drill against a database migrated by NUQLA before merging. Keep scoped authorization and assigned-trip facts authoritative across modules.
4. Connect actual captain review and private document sources, then dispatch, booking, trip transitions and cash settlement. Preserve all original Figma screens. Paid provider and wallet behavior requires the product scope and provider decisions described below.
5. Complete end-to-end journeys on original rider, captain and control applications, including device and accessibility verification. Qualify Redis, provider sandbox, production backup and restore, telemetry, deployment and rollout.

## Release evidence and external decisions

At this audit Trello had 128 acceptance checkboxes in card descriptions and zero marked as verified. Those unchecked boxes include previous delivered work, so they cannot be used as an estimate of implementation progress. Use item-level evidence before updating them. The published production contract manifest has 16 of 188 operations (8.5% API coverage); the candidate has 17. API coverage, design preservation and CI success are separate from launch acceptance.

The approved operating scope in `docs/architecture/operating-scope.md` is Yemen, YER, cash and Google Maps. The same decision defers electronic wallets and payment providers until selection. Full launch acceptance needs an explicit decision on that scope, approved fare and category rules, document/refusal and retention policy, and authorized sandbox or production configuration for SMS, Maps, private storage, push and any selected payments provider. Keep credentials in the deployment secret store. Record which flows are accepted and which stay disabled in the relevant issue and Trello card.
