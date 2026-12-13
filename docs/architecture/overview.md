# NUQLA architecture — initial baseline
Status: proposed contract-first modular monolith; the API health endpoint is implemented, other operations are planned. Flutter screens are exported design widgets and still need feature integration.
## Runtime
Three independent Flutter apps (Rider, Captain, Control) use the shared nuqla_api_client generated from the versioned OpenAPI contract. Each app owns feature presentation/application state and routes. The server is the authority for identity, prices, assignments, trip transitions and all money movements.
ASP.NET Core .NET 10: Nuqla.Api (composition, HTTP/SignalR, auth, input validation) -> Nuqla.Application (use cases, ports, transactions) -> Nuqla.Domain (aggregates, invariants). Nuqla.Infrastructure implements application ports; Nuqla.Contracts defines transport-only records; Domain does not reference the other projects. Start with a modular monolith; split only on demonstrated operational need.
Proposed PostgreSQL/PostGIS (durable system of record), Redis (presence/cache/short-lived coordination, not financial truth), transactional outbox, background workers, SignalR (authorized actor/trip groups), private object storage for documents, provider adapters for SMS, payments, geocoding and push. These services are not yet implemented.
```mermaid
flowchart TB
  R[Rider Flutter] --> CL[Generated Dart API client]
  C[Captain Flutter] --> CL
  A[Control Flutter] --> CL
  CL --> API[ASP.NET Core API v1]
  API --> APP[Application use cases]
  APP --> D[Domain invariants]
  API --> I[Infrastructure composition]
  I --> APP
  I --> PG[(PostgreSQL / PostGIS)]
  I --> RED[(Redis)]
  I --> P[Provider adapters]
  I --> O[Transactional outbox]
  O --> S[SignalR and workers]
```
## Module ownership
Identity; Riders and Places; Captains and Fleet; Geography; Pricing; Dispatch; Trips; Safety; Wallet ledger; Payments; Settlements; Promotions; Support and Notifications; Control and Reporting; Audit. Keep internal state private; communicate through explicit application commands or events. For shared transactions, record and test invariants.
## Contract discipline
OpenAPI 3.0.3 is the initial single source, generated C# records and Dart models/client are committed. All operations except health are planned, not exposed at runtime. Transport types do not replace domain invariants. Use UTC date-time, UUIDs, integer minor currency units, stable machine-readable codes, cursor pagination, Idempotency-Key scoped to actor+operation+payload and If-Match for optimistic concurrency. Validate all server-side; client-supplied prices/roles/status are never authoritative.
Permission rules require both a role policy and resource ownership/scope. Admin sensitive decisions require distinct approver and requester and audit. Public endpoints require abuse throttling. Provider webhook authentication, replay protection, payment and ledger reconciliation are release gates. Currency, country, providers and financial policy require product approval.
## Trip state machine (proposal)
```mermaid
stateDiagram-v2
  [*] --> searching
  searching --> assigned
  assigned --> arriving
  arriving --> arrived
  arrived --> inProgress: valid start code
  inProgress --> completed
  searching --> cancelled
  assigned --> cancelled
  arriving --> cancelled
  arrived --> noShow
  arrived --> cancelled
```
All transitions are server-authorized and transactionally versioned; terminal states cannot be reopened by ordinary clients. Exceptional operator actions require explicit policy.
## Acceptance
Every screen (60 Rider, 53 Captain, 75 Control) has traceability in docs/contracts/screen-traceability.json. Candidate bindings are proposals until field, interaction, role, loading/error/empty/offline and end-to-end tests prove integration. No card is complete on schema or coverage alone.
