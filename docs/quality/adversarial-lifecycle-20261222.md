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
