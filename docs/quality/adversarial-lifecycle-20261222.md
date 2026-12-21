# Adversarial lifecycle qualification (2026-12-22)

Baseline: 388651fde80b11c46f9887154e32d9ac2ac80258 (main including #119).
Issue #120. Dedicated test branch only; production code unchanged.

## Evidence policy
GitHub Actions runs all new cases against the exact test commit; PostgreSQL 17 uses
isolated migrated databases ending in _test. Gateway/artifact/report-source doubles
are synthetic; no live provider, customer data or production system is involved.
A failing test is evidence only if it compiles, executes its intended assertion,
and is distinguished from setup errors. This initial document is a test inventory,
not an assertion that CI has already completed.

## Coverage and expected invariants
- Ticket creation, replies, closure and control update: reject persistence-invalid NUL text
  without changing version/state; reject closure timestamp preceding assignment; controls for
  ownership, closed state and duplicate attachments.
- Inbox and notice drafts: reject persistence-invalid strings; recipient-set confirmation and
  read ownership controls.
- Attachment verification: reject persistence-invalid immutable evidence; four mismatch cases,
  link immutability control.
- Personal expenses: invalid notes and amount boundaries.
- Cash reconciliation: period must remain nonempty after PostgreSQL precision conversion;
  signed amount and exclusive upper bound control.
- Report export: download ownership and expiry control; real DB checks on ready_at; poison job
  from deterministic duplicate external-source metrics; valid report control.
- Payment quotation: race at 19 outstanding quotes using two isolated contexts with a bounded
  SQL count barrier, for each of top-up and transfer; verify persisted count and returned status.
- Transfer to full wallet: synthetic upper bound; assert rollback of money, quote and receipt,
  then assert a typed domain/application conflict rather than a database exception.

The NUL cases target internal/domain entry points, not a proven HTTP validation bypass.
The ready_at cases directly test database constraints, not a demonstrated public API mutation.
The duplicate report rows are injected at the trusted source boundary and do not prove that
the production report source emits duplicates.
The prior rounds' suites remain separate. This is not exhaustive proof of every API operation.

- Trip meter/tracking cross-domain consistency for equal-time stationary samples, later stationary control, and rejection of reassignment after trip start. The equal-time case is a policy consistency expectation, not a demonstrated wrong fare.
- Promotion code/title and wallet internal transfer notes: reject text that PostgreSQL cannot store.

## Executed evidence — final test commit 9b7f543d393b97d5978c7a2d67eed0f33039799e
GitHub Actions: https://github.com/ameenalqershi/nuqla/actions/runs/50927926299
- Domain job https://github.com/ameenalqershi/nuqla/actions/runs/50927926299/job/157212646319 — 37 executed, 20 failed, 17 passed, 0 skipped.
- PostgreSQL job https://github.com/ameenalqershi/nuqla/actions/runs/50927926299/job/157212645900 — 7 executed, 6 failed, 1 passed, 0 skipped.
- Combined: 44 executed, 26 failing assertions, 18 passing, zero skipped. No compilation/setup failures. The first smaller run (50927698325) independently reproduced the original 22 failures; counts are NOT additive.

| ID | Priority | Observed evidence | Failing cases |
|---|---|---|---:|
| ADV4-01 | P1 | Ticket assigned +10 min, closed +5 min, status Closed/version 3 | 1 |
| ADV4-02 | P2 | NUL accepted in constructor, reply, close, administrative update; state/version changes | 6 |
| ADV4-03 | P2 | RecipientNotice title/body/kind/resourceKind accept NUL | 4 |
| ADV4-04 | P2 | NoticeDraft title/body accept NUL | 2 |
| ADV4-05 | P1 | Attachment invalid object version produces Ready/version 3 | 1 |
| ADV4-06 | P2 | CaptainExpense notes accept NUL | 1 |
| ADV4-07 | P1 | CashSettlementDraft accepts period whose endpoints collapse into one PostgreSQL microsecond | 1 |
| ADV4-08 | P1 | QuoteTopUpAsync: 19 initial quotes, both concurrent commands succeeded, 21 stored | 1 |
| ADV4-09 | P1 | QuoteTransferAsync: 19 initial quotes, both concurrent commands succeeded, 21 stored | 1 |
| ADV4-10 | P2 | Full recipient wallet: DbUpdateException/23514, balances and receipt correctly rolled back | 1 |
| ADV4-11 | P1 | Ready exports accept missing ready_at or ready_at > expires_at in DB | 2 |
| ADV4-12 | P1 | Duplicate metric from synthetic source: InvalidOperationException, status Queued, writes=0 | 1 |
| ADV4-13 | P1 (policy review) | LocationAcceptancePolicy Accepted, TripMeter.Invalidated=True for stationary equal-timestamp sample | 1 |
| ADV4-14 | P2 | PromotionTerms code/title accept NUL | 2 |
| ADV4-15 | P2 | WalletTransfer internal notes accept NUL | 1 |

These are failing test assertions grouped into 15 findings, not 26 independent root causes.
Prioritize atomic quotation caps, report queue terminal failure, database status integrity and consistent tracking/meter timing. The equal-timestamp behavior needs an explicit product policy: reject ambiguous data before accepting it, or handle a stationary sample without invalidating continuity; no observed real fare loss.
NUL cases are internal-domain invariant tests, not demonstrated HTTP bypasses. Raw SQL tests demonstrate missing defense-in-depth constraints only. No real financial loss was observed. All test data and adapters are synthetic; results do not claim exhaustive coverage of every API operation.
