# Operating decisions — 2026-12-13

Owner-approved initial scope: Yemen, ISO currency YER, Google Maps, a replaceable
experimental SMS service, and direct cash collection. Electronic wallets and
payment-provider integrations are deferred until the owner selects them.

Development SMS is explicitly opt-in and must never be enabled in Production.
Codes are delivered to a private local outbox for testing, never included in HTTP
responses. Google server credentials belong in environment/secret configuration;
mobile/web map keys must have the appropriate application and API restrictions.
No provider credential is committed. Missing provider configuration fails clearly.

Financial values use integer minor units (100 minor units per YER). Development
tariffs and seeded geography are examples, not approved commercial tariffs.
Cash is marked collected only by the assigned captain after completion, with an
idempotent, version-checked command using the server's final fare.

Contract coverage and a successful preview are not evidence that every workflow
is implemented. Runtime operation status and acceptance evidence must reflect
the endpoints and application journeys actually tested.
