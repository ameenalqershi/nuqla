# CON-01 — contract-only acceptance
Owner scope clarified: match the three existing Flutter designs to a complete transport specification. Do not require implementation of business services, databases, UI handlers or provider integrations for closure of this contract task.

## Acceptance boundary
- All 188 design screens, the 2,420 extracted text nodes and the 592 registered actions are inventoried. Mapped field references must exist in request/response schemas reachable by screen and actor.
- Each functional action has a contract or explicit local/navigation/preview classification, including known visible actions missing from the registry.
- Specify HTTP method, path, authorization and resource scope, request/response, error cases and required headers; document cross-field invariants and command sequence. Draft workflow policies are design decisions, not established business facts.
- Generate identical wire shapes for C# and Dart; validate every required field, reject invalid types and ranges; test generated operation transport against the specification. Verify reproducible generation and successful CI.
- Real endpoint implementation, integration with providers, actual authorization enforcement, runtime UI binding, migrations, and end-to-end production tests belong to their existing implementation cards, not CON-01. See acceptance-gaps.md for implementation handoff.

## Contract-level decisions
- Settlements, prices, vehicle categories and zones change through an immutable proposal that a different member of staff approves, guarded by digest, expiry and version. A refund is also decided by someone other than its requester.
- Owner policy of 2026-12-20: suspending or reactivating a rider or captain, and approving a financial reconciliation, need one authorized member of staff and no second approval. Each is written to the audit log in the same transaction.
- Notification confirmation consumes a preview identifier; an expired preview must be regenerated.
- Payment top-up and transfer confirmation consumes an actor-bound quote. A single rating can request a rider tip; standalone tip cannot duplicate it.
- Attachment/document flow: request signed upload, upload raw bytes to storage, complete, poll until ready, then reference verified upload/attachment ID. Storage credentials and payment callback protocols are provider-specific implementation details, not invented here.
- Map route uses ordered WGS84 points, meters and seconds. Share token is opaque and expires/revokes; public snapshot is redacted.
- SignalR Subscribe/Unsubscribe request/receipt plus subscription.revoked control event complement the seven domain event schemas. Snapshot operations remain authoritative.
- Provider configuration, actual business limits, thresholds, currency minor-unit conversion, and local policy still require product/provider confirmation; the contract explicitly identifies these as configuration or policy rather than guessing integration behavior.
