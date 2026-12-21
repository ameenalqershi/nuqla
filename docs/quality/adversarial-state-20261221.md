# Independent adversarial state qualification — round 2
Baseline: 97147baa2267b1b280f3e82c06c91fb85e42dadc (main). Related: #106, #107, #111.
This is a test-only branch, not production or release authorization. No external payments, live users or VPS test runs.

## Hypotheses and controls
- Settlement amount: signed 64-bit range, mathematical BigInteger oracle, remittance, both normal and overflowing values.
- Incident: invalid decision/notes must not mutate aggregate; invalid coordinate repeat/NaN must be rejected.
- Clocks: OTP before issuance, consumed account challenge, top-up/transfer chronology, sub-storage-precision lifetime; clocks are controlled test inputs, not evidence of a remote attack.
- Rejected operations: dispatch, busy captain, documents, support, notice recipient identity, trip challenge, terminal payment, promotion scope.
- Financial and geographic oracles: 500 deterministic fare computations, bounded ledger legs, financial report shares and geographic distances.
- HTTP/PostgreSQL: malformed saved-place conditional header, NUL persistence/rollback/key reuse, concurrent compare-and-swap, OTP canonical phone and clock regression.

## Evidence
Pending GitHub Actions. A red domain test establishes only the failing domain invariant, not necessarily a reachable public API or a committed database change. A red HTTP test with a successful control and persisted-state assertion establishes the specific observed backend behavior. No result is presumed.
