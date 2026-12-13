# CON-01: distinction between specification conformance and real acceptance

## Verified at this stage
- The source-text semantic inventory covers 188 screens and 2,420 nodes, with field references bound to Figma node IDs and text hashes. The registry inventory covers 592 registered controls. The CI gate verifies referenced models/properties/query parameters and the availability of a compatible operation for each mapped field, plus control identifiers and destinations.
- This is a reviewed proposed mapping, not a proof of rendering dynamic values, actual request sequencing, or every visible clickable element. Unmapped static copies may still need conditional guards. A field reference is not proof that the business semantics or units are correct.
- Typed dashboard/report models replace generic metric lookups for the visible detailed reports. Money uses integer minor units. Quote-only top-up and transfer commands prevent relying on a second client-provided amount/recipient, subject to actual server enforcement.
- The transport suite checks the generated Dart client with deterministic test responses. The only live ASP.NET Core API operation is health; the real 404 test checks ProblemDetails. Mock transport does not qualify a business endpoint.

## Explicit acceptance blockers and requirements
| Area | Pending actual acceptance |
|---|---|
| All applications | Generated visual widgets still contain design-time sample text; editable inputs, validation, state providers, loading/error guards, selected-resource IDs and API handlers must replace preview navigation. |
| Rider search and booking | Local search history, map provider, coordinates and geocoding, GPS permission, provider selection, quote expiry, immutable server fare and cancellation checks. |
| Rider active trip | Some visible call/share/details controls are absent from navigation registry; connect authenticated contact/short-lived share sessions, route updates and correct state transitions. |
| Rider settings | Toggle language/notifications, change phone with challenge, delete account only after identity verification and wallet settlement. |
| Rider rating | Ensure one rating and tip without double charge; define an atomic or recoverable command sequence. |
| Captain | Registration OTP and verified uploads, vehicle field entry (including category/color/seats), duty and break state, demand map, support and emergency contact. Visible support/safety controls and call buttons require handlers. |
| Captain cash confirmation | Verify assigned captain, completed cash trip, server-derived amount and single confirmation. Never mark collection by navigation alone. |
| Control | Correct rider-versus-captain filters and account action routing; staff role scope, account suspension/reactivation, safe document access. |
| Sensitive decisions | Preview/review screens must not execute a financial or account mutation before final approval. Approval must identify the exact immutable command and record version, enforce separation of duties and audit. |
| Financial integrations | Provider-specific callback signatures, checkout, reconciliation, retries and real provider sandbox credentials are not yet verified. Do not fabricate integration with providers named in mockups. |
| Real-time | Hub, outbox delivery, token revocation, resource-scoped subscriptions, gap recovery, no mock transition as real status. |
| Sharing & uploads | Object storage, secure signed upload, content verification, authorized download, short-lived public share resolution/revocation and provider-specific protocols remain implementation tasks. |
| Operations | Test actual API routes, methods, statuses, content types, auth, payloads, state changes, concurrency, failures and full journeys against real database; then verify on all three Flutter applications. |

The acceptance target is zero unresolved functional fields and controls, zero unsupported state transitions, zero undocumented public API routes, and passing end-to-end acceptance for each supported journey. No percentage of production integration is asserted based on fixture or navigation tests.

## Scope correction
At the owner's direction, the implementation tasks above are handoff requirements, not blockers to completing the contract-only phase. Contract acceptance is specified separately in contract-acceptance.md. No implementation claim follows from acceptance of a specification.
