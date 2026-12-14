# NUQLA architecture

## ADR 1 · One API and three client applications

Rider, Captain and Control use their original Flutter screen registries and the shared Dart client generated from OpenAPI v1. Each application owns its presentation state. The .NET 10 API owns identity, authorization and the decisions that affect fares, assignments, trips and money. A modular monolith lets related commands share a PostgreSQL transaction and gives each feature one implementation of its invariants. Splitting a service requires a demonstrated operational need.

The API currently serves health, authentication, sessions, profiles, preferences, saved places and location search. The implementation manifest and route registration test identify the exact public operations on each revision. The approved screens, implemented bindings and pending journeys are tracked separately. [Operation manifest](../contracts/implemented-operations.json) · [Original screen bindings](../design/runtime-integration.md)

```mermaid
flowchart LR
  R[Rider] --> CL[Shared Dart client]
  C[Captain] --> CL
  A[Control] --> CL
  CL --> API[API v1]
  API --> APP[Application]
  APP --> D[Domain]
  API --> I[Infrastructure]
  I --> APP
  I --> PG[(PostgreSQL)]
  I --> P[Provider adapters]
  PG -. outbox delivery planned .-> S[Worker and SignalR]
  I -. planned .-> RED[(Redis)]
```

### Backend dependencies

| Production project | Responsibilities | Allowed direct project references |
| --- | --- | --- |
| Nuqla.Api | HTTP, authentication, input validation and wiring adapters to ports | Application, Infrastructure, Contracts |
| Nuqla.Application | Use cases, resource authorization, transaction boundaries and ports | Domain, Contracts |
| Nuqla.Domain | Aggregates, invariants and state transitions | None |
| Nuqla.Infrastructure | EF Core, PostgreSQL and provider adapters implementing application ports | Application, Domain |
| Nuqla.Contracts | Generated transport records, wire validation and embedded OpenAPI schema | None |

A normal build evaluates these rules for the selected configuration, including project references introduced by imports. The boundary check reports `NUQLA001` with the source project and rejected path. MSBuild can report dependency cycles earlier during restore. Run `dotnet test backend/Nuqla.sln` to exercise the production graph and regression cases. [Build rules](../../backend/Directory.Build.targets) · [Architecture tests](../../backend/tests/Nuqla.IntegrationTests/ProjectBoundaryTests.cs)

Features own their state and expose application commands, queries or events to other features. The main boundaries are Identity, Riders and Places, Captains and Fleet, Geography, Pricing, Dispatch, Trips, Safety, Wallet, Payments, Settlements, Promotions, Support and Notifications, Control and Reporting, and Audit. A command that spans features must name the participating writes and test their commit and rollback together.

## ADR 2 · PostgreSQL owns durable state

PostgreSQL 17 with EF Core and Npgsql stores accounts and sessions under `identity`, saved locations under `customers`, and outbox and idempotency records under `foundation`. Infrastructure owns the mappings and migrations. Explicit migrations run with a deployment credential. The readiness endpoint checks database connectivity and pending migrations. [Persistence](persistence.md) · [Local database](../../infra/docker/README.md)

Use UTC timestamps, UUIDs and integer minor units. Replayable writes bind an idempotency key to the actor, operation and payload. A retry with a different payload fails. Versioned updates check the resource version. Authorization checks both actor permissions and resource scope. Sensitive administrative decisions require a distinct approver and an audit record. The approved initial operating scope is Yemen, YER, Google Maps and direct cash collection. [Identity and profile](identity.md) · [Operating decisions](operating-scope.md)

Public endpoints require abuse throttling. Before enabling a payment provider, authenticate its webhook deliveries, reject replays, and reconcile provider transactions with the wallet ledger. Commercial tariffs and additional providers require owner approval. [Operating decisions](operating-scope.md) · [Qualification requirements](../contracts/acceptance-gaps.md)

Redis is proposed for short-lived presence and cache entries. Cache loss must be recoverable from authoritative state or fresh presence. Assignment, financial and authorization decisions depend on durable evidence. PostGIS is proposed for spatial queries as the geography module grows.

## ADR 3 · Deliver committed events through an outbox

Write the business mutation and its outbox message in the same PostgreSQL transaction. A rollback removes both. The foundation provides the table, event ID and unpublished index. A future worker will publish committed messages and retry delivery. Consumers must tolerate duplicate event IDs.

The proposed SignalR hub authenticates each subscription and selects groups according to the actor's current scope. A revoked session, reassignment, sequence gap or reconnect requires a new authorization check and an authoritative snapshot. Outbox delivery and the hub are pending. The realtime contract specifies sequencing, revocation and recovery. [Realtime contract](../contracts/realtime.md)

## ADR 4 · Supply deployment configuration outside the repository

The API reads its database connection from `ConnectionStrings__Nuqla`, the OTP HMAC key from `Identity__OtpHashKey`, and the persistent Data Protection directory from `Identity__KeyDirectory`. The Google adapter reads `Maps__GoogleApiKey`. Development SMS requires the Development environment, explicit provider selection and a private outbox directory. Production SMS, private document storage and payment adapters require their own deployment configuration and qualification. [Development configuration](../development.md) · [Operating decisions](operating-scope.md)

## Proposed trip state machine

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

The server authorizes each transition and updates its version in the transaction. Terminal states are final for ordinary clients. Exceptional operator actions require explicit policy.

## Acceptance

The screen inventory covers 60 Rider, 53 Captain and 75 Control screens. Each journey needs evidence for its fields and actions, actor scope, failure and offline states, and end-to-end behavior. [Screen traceability](../contracts/screen-traceability.json) · [Contract acceptance](../contracts/contract-acceptance.md)
