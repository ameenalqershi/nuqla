# Realtime v1 — proposed, not implemented
The authoritative wire definitions are in openapi.v1.json x-realtime and the generated DTOs. REST operations remain the source of truth. The hub is not exposed yet.
## Security and connection lifecycle
- Authenticate and validate actor status, token expiration and authorization on every subscription. Server chooses group identifiers; no arbitrary joins based on client IDs.
- Rider and captain may only subscribe to their assigned trip. Captains receive only offers addressed to them. Staff require explicit permissions and scope. Revoke subscriptions on reassignment, cancellation, suspension or session revocation.
- Use TLS in deployed environments. Avoid PII, tokens and financial details in event logs. Send targeted minimal invalidations; fetch authoritative state via REST.
## Consistency
- Emit after durable state commit through a transactional outbox. A per-stream sequence and eventId support duplicates and gap detection; resourceVersion identifies state version. No global ordering or exactly-once promise.
- Subscribe before snapshot; buffer events until the snapshot completes, then refetch when any buffered event is newer or ordering cannot be proven. Gap, reconnect, token rotation and stale subscription require a fresh authorized snapshot. Never apply an event as evidence of payment success without server state.
- No guaranteed replay in v1. Slow clients have bounded queues; overflow forces snapshot. Treat stream IDs as opaque.
## Acceptance tests (pending implementation)
Actor isolation and staff permissions; stale token/revocation; offer expiry; duplicates; out-of-order events; dropped connection and gap; snapshot race; no events before commit; outbox retry; authorization after reassignment; no leak of other actors' coordinates.

## Hub method wire contract
Subscribe(SubscriptionRequest) returns SubscriptionReceipt with server-selected stream ID, current sequence and resource version. Resource ID is required for trip/payment scope and forbidden for actor-owned aggregate streams unless explicitly defined by policy. Unsubscribe(UnsubscribeRequest) is idempotent, actor scoped and returns no payload. subscription.revoked carries SubscriptionRevokedEvent; stop consuming the stream and reacquire an authorized snapshot when permitted.
