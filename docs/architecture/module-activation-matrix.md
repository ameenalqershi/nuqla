# Six-module activation and closure matrix

Snapshot: approved baseline `8cba01c6b0b1d9d5e5d0eb259e31433cb8fbad19`, synchronized with main `2e34cdcb6b8e688e504dccc6d02ffcb95c517409` at `020497898913a66ec800ccaee9da8e42607c0f68`. Supervisor reports 4,454 backend tests, no skips/failures, for batch 16; prior exact ADM `edd6bf5` CI 8/8. This is a coordination record, not acceptance or authorization.

Canonical OpenAPI contains 56 operations across the six work items. Exactly one is currently in implemented-operations.json (listPricing); all others remain disabled. DONE refers only to the existing route, not closure of its issue. REMAINING means a potentially separable qualification increment, not permission to activate; BLOCKED means a named authority/policy/source or acceptance gate is missing. Owners must confirm the matrix against their latest branch evidence.

All rows require actual authorized original-screen journey, canonical typed response/error contract, actual PostgreSQL and negative tests as applicable, review and exact CI before production activation. No substitute pages, fabricated authorities, data or automatic blanket registration.

## CAP-02 — issue #9 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `updateVehicle` | `PUT /api/v1/captains/me/vehicle` | REMAINING | FleetCatalog schema, exact own-vehicle/version scope; CAP-02 original screen journey | Qualify catalog routes separately, confirm authority and traceability. |
| `setAvailability` | `PUT /api/v1/captains/me/availability` | BLOCKED | CAP-01 approved review evidence, durable duty and MAP location/destination policy | Provide real review and location authority; qualify duty HTTP handlers and races. |
| `listVehicles` | `GET /api/v1/vehicles` | BLOCKED | IFleetVehicleReadAuthority / ID-02 resource scope | Supply durable scoped authority; verify original administrative list. |
| `reviewVehicle` | `POST /api/v1/vehicles/{id}/decision` | BLOCKED | CAP-01 and ID-02 independent approval authority | Qualify review command with actual evidence and audit. |
| `listCategories` | `GET /api/v1/vehicle-categories` | REMAINING | Read-only migrated TestServer/session acceptance qualified at CAP b2e5bd2; original catalog consumer and explicit activation decision still required | Map only MapFleetCategoryCatalog after exact authorization; do not map MapFleetCatalog or own-vehicle write. See bounded review below. |
| `updateCategory` | `PUT /api/v1/vehicle-categories/{id}` | BLOCKED | Scoped fleet category administration and independent approval | Qualify real authorized versioned administration. |
| `setHomewardMode` | `PUT /api/v1/captains/me/homeward-mode` | BLOCKED | CAP-01 approved review evidence, durable duty and MAP location/destination policy | Provide real review and location authority; qualify duty HTTP handlers and races. |

## MAP-01 — issue #10 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `updateLocation` | `POST /api/v1/captains/me/location` | BLOCKED | Approved LocationAcceptancePolicy, actual CAP actor/presence, privacy and retention | Qualify policy, location authority and original captain update journey. |
| `getTripLocation` | `GET /api/v1/trips/{id}/location` | BLOCKED | ITripTrackingAuthority / TRP and ID-02; approved route provider for geometry | Qualify participant access, current trip and route privacy. |
| `listZones` | `GET /api/v1/zones` | BLOCKED | IZoneAdministrationAuthority, approved city/zone data; no legacy qualification routes | Use scoped registration and qualify each exact operation. |
| `createZone` | `POST /api/v1/zones` | BLOCKED | IZoneAdministrationAuthority, approved city/zone data; no legacy qualification routes | Use scoped registration and qualify each exact operation. |
| `updateZone` | `PUT /api/v1/zones/{id}` | BLOCKED | IZoneAdministrationAuthority, approved city/zone data; no legacy qualification routes | Use scoped registration and qualify each exact operation. |
| `listCaptainLocations` | `GET /api/v1/captains/locations` | BLOCKED | ICaptainLocationAuthority / CAP and ID-02 | Supply complete scoped location source; verify privacy and UI. |
| `getFleetSnapshot` | `GET /api/v1/fleet/snapshot` | BLOCKED | IFleetDemandAuthority, approved FleetDemandReadPolicy, current CAP/DSP/TRP state | Provide actual source, freshness and scoped aggregate evidence. |
| `getDemandMap` | `GET /api/v1/demand-map` | BLOCKED | IFleetDemandAuthority, approved FleetDemandReadPolicy, current CAP/DSP/TRP state | Provide actual source, freshness and scoped aggregate evidence. |
| `getMapContext` | `POST /api/v1/locations/context` | BLOCKED | ICityGeographyAuthority, approved city data and real selected point | Qualify actual authority and original context slots. |
| `getTripRoute` | `GET /api/v1/trips/{id}/route` | BLOCKED | ITripTrackingAuthority / TRP and ID-02; approved route provider for geometry | Qualify participant access, current trip and route privacy. |

## PRC-01 — issue #11 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `quoteFare` | `POST /api/v1/fare-quotes` | BLOCKED | CAP-01 review evidence, MAP location/zone/route, approved fare request limits/policy, tariffs and category mapping; 503 contract | Qualify AddVerifiedFareRequests and selected MapVerifiedFareRequests, real pickup/destination journey; booking revalidation separately TRP/FIN. |
| `listPricing` | `GET /api/v1/pricing-rules` | DONE (existing route) | Existing Program/manifest registration; not full PRC acceptance | Retain exact route and regressions; no implicit write activation. |
| `updatePricing` | `PUT /api/v1/pricing-rules/{id}` | BLOCKED | ScopedPricingAdministration with independent approval/audit authority | Qualify real versioned update and original admin screen. |
| `quoteFareOptions` | `POST /api/v1/fare-quotes/options` | BLOCKED | CAP-01 review evidence, MAP location/zone/route, approved fare request limits/policy, tariffs and category mapping; 503 contract | Qualify AddVerifiedFareRequests and selected MapVerifiedFareRequests, real pickup/destination journey; booking revalidation separately TRP/FIN. |

## ENG-01 — issue #19 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `listPromotions` | `GET /api/v1/promotions` | BLOCKED | Approved PromotionQuotaPolicy, catalog authorization and original admin journeys | Qualify per-operation MapPromotionOperations with real policy. |
| `createPromotion` | `POST /api/v1/promotions` | BLOCKED | Approved PromotionQuotaPolicy, catalog authorization and original admin journeys | Qualify per-operation MapPromotionOperations with real policy. |
| `updatePromotion` | `PUT /api/v1/promotions/{id}` | BLOCKED | Approved PromotionQuotaPolicy, catalog authorization and original admin journeys | Qualify per-operation MapPromotionOperations with real policy. |
| `checkCoupon` | `POST /api/v1/coupons/check` | BLOCKED | IRiderCouponTripFactsSource, actual pricing quote facts, approved discount rounding | Qualify scoped eligibility and exact quote evidence; redemption transaction separately TRP. |
| `getReferral` | `GET /api/v1/referral` | BLOCKED | ReferralSharePolicy, attribution window and real signup integration | Qualify persisted referral provisioning/read without inventing codes. |
| `listIncentives` | `GET /api/v1/incentives` | BLOCKED | IIncentiveTripSource / completed TRP facts; FIN for settlement | Qualify actual progress source; settlement separately ledger. |

## ENG-02 — issue #20 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `listNotifications` | `GET /api/v1/notifications` | REMAINING | Support repository, recipient identity and live session, migrated schema | Qualify AddSupportRepository/AddSupportInbox + selected routes, actual original inbox journey. |
| `sendNotification` | `POST /api/v1/notifications` | BLOCKED | INoticeAudienceAuthority, approved publication policy; actual worker/push provider for delivery | Qualify preview/send separately; publication and push independently accepted. |
| `readNotification` | `POST /api/v1/notifications/{id}/read` | REMAINING | Support repository, recipient identity and live session, migrated schema | Qualify AddSupportRepository/AddSupportInbox + selected routes, actual original inbox journey. |
| `createTicket` | `POST /api/v1/tickets` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `listTickets` | `GET /api/v1/tickets` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `getTicket` | `GET /api/v1/tickets/{id}` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `updateTicket` | `PUT /api/v1/tickets/{id}` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `addTicketMessage` | `POST /api/v1/tickets/{id}/messages` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `closeTicket` | `POST /api/v1/tickets/{id}/close` | BLOCKED | ISupportTripAuthority, ISupportAssignmentAuthority, resource policy, attachment verification where relevant | Qualify AddSupportTickets with actual authorities and original ticket journeys. |
| `createAttachmentUpload` | `POST /api/v1/attachments/uploads` | BLOCKED | IPrivateAttachmentStorage, actual resource policy, verification worker; explicit storage 503 for unavailable paths | Qualify private storage and verification end to end, no fake links. |
| `getAttachmentAccess` | `GET /api/v1/attachments/{id}/access` | BLOCKED | IPrivateAttachmentStorage, actual resource policy, verification worker; explicit storage 503 for unavailable paths | Qualify private storage and verification end to end, no fake links. |
| `previewNotification` | `POST /api/v1/notifications/preview` | BLOCKED | INoticeAudienceAuthority, approved publication policy; actual worker/push provider for delivery | Qualify preview/send separately; publication and push independently accepted. |
| `getSupportSummary` | `GET /api/v1/tickets/summary` | BLOCKED | Approved SupportInformationOptions and current authorized summary scope | Provide approved contact and scope; qualify original support screens. |
| `getSupportContact` | `GET /api/v1/support/contact` | BLOCKED | Approved SupportInformationOptions and current authorized summary scope | Provide approved contact and scope; qualify original support screens. |
| `completeAttachmentUpload` | `POST /api/v1/attachments/uploads/{id}/complete` | BLOCKED | IPrivateAttachmentStorage, actual resource policy, verification worker; explicit storage 503 for unavailable paths | Qualify private storage and verification end to end, no fake links. |
| `getAttachmentUploadState` | `GET /api/v1/attachments/uploads/{id}` | BLOCKED | IPrivateAttachmentStorage, actual resource policy, verification worker; explicit storage 503 for unavailable paths | Qualify private storage and verification end to end, no fake links. |

## ADM-01 — issue #21 (feature owner)

| Operation | Route | Status | Dependency / gate | Next smallest action |
|---|---|---|---|---|
| `getDashboard` | `GET /api/v1/dashboard` | BLOCKED | IReportDataScope, IDashboardReportSource with actual fleet/trips/finance/alerts/reviews | Bind real source and current fence; opt-in original Control-01 widget qualified at edd6bf5, chart still unbound. |
| `queryReport` | `POST /api/v1/reports/query` | BLOCKED | IReportDataScope + IReportRows complete authorized per-operation source | Implement real filtered source, pagination and original report/filter journey. |
| `createExport` | `POST /api/v1/reports/exports` | BLOCKED | Real report scope/rows, approved worker/retention, private storage root and HTTPS gateway; PDF renderer or explicit format policy | Qualify durable queue, authenticated download, retention schedules and original export screens. |
| `getExport` | `GET /api/v1/reports/exports/{id}` | BLOCKED | Real report scope/rows, approved worker/retention, private storage root and HTTPS gateway; PDF renderer or explicit format policy | Qualify durable queue, authenticated download, retention schedules and original export screens. |
| `listEvents` | `GET /api/v1/events` | BLOCKED | IReportDataScope + IDashboardReportSource actual scoped event stream | Provide durable cursor/permission/source authority and original event screen. |
| `getReportSummary` | `POST /api/v1/reports/summary` | BLOCKED | IReportDataScope + IDashboardReportSource actual scoped aggregates/history | Qualify complete metrics and exact filters; original screens. |
| `getDemandForecast` | `GET /api/v1/demand-forecast` | BLOCKED | IReportDataScope + IDashboardReportSource, actual fleet/history and approved ForecastPolicy | Qualify composite freshness, sample assumptions and original forecast screen. |
| `getAnalyticsSummary` | `GET /api/v1/dashboard/analytics` | BLOCKED | IReportDataScope + IDashboardReportSource actual scoped aggregates/history | Qualify complete metrics and exact filters; original screens. |
| `getTripReport` | `POST /api/v1/reports/trips/summary` | BLOCKED | IReportDataScope + ITripReportSource / TRP and FIN exact cohort | Provide real trip and financial evidence; qualify original trip screen. |
| `getRevenueReport` | `POST /api/v1/reports/revenue/summary` | BLOCKED | IReportDataScope + IOperationalReportSource / FIN realized ledger/payment facts | Qualify real ledger source and original detail screens. |
| `getCaptainReport` | `POST /api/v1/reports/captains/summary` | BLOCKED | IReportDataScope + IOperationalReportSource / DSP duty history ratings | Qualify complete authorized denominators and original captain report. |
| `getRiderReport` | `POST /api/v1/reports/riders/summary` | BLOCKED | IReportDataScope + IOperationalReportSource / ID-02 identity, TRP cohort and ENG-02 classified support | Retain exact support bridge evidence; supply actual rider/trip scope. |
| `getPaymentReport` | `POST /api/v1/reports/payments/summary` | BLOCKED | IReportDataScope + IOperationalReportSource / FIN realized ledger/payment facts | Qualify real ledger source and original detail screens. |

## ADM-01 acceptance closure (#21)

| Issue criterion | Status and evidence | Owner/dependency / smallest action |
|---|---|---|
| Authorized filters and stable pagination | DONE for qualified domain/HTTP test composition; BLOCKED for production source | ADM + ID-02: implement actual IReportDataScope and exact IReportRows, verify source-specific access. |
| Aggregation definitions and explicit forecast assumptions | DONE as implemented/tested algorithms, BLOCKED on approved definitions and real history | ADM + TRP/FIN/DSP/CAP/MAP/ENG/ID-02: approve denominators, time windows, currency, forecast sample/threshold policy and provide actual facts. |
| Async exports and expiry | DONE for queue, CSV, owner/expiry/retention on real PG/filesystem test composition; BLOCKED on production | ADM/deployment: approve private root/gateway/schedules/session policy and Arabic PDF renderer or explicit unsupported-format product decision; qualify real report data. |
| Versioned API/DTO and original screen traceability | DONE for 13 prepared operations, generated-client controller, opt-in Control-01 textual fields and widget test; REMAINING for other screens/chart and canonical 503 | ADM + serial runtime owner: no static sample graph interpreted as data; map audited slots and test. Generator/clients need exact claim and coordinated review. |
| Functional/integration/authorization/failure tests | DONE for prepared module and real PG integration under explicitly controlled authorities; REMAINING production provider and whole journey | ADM + QA: run actual composition, deny missing/invalid scope and stale evidence; no mocks as production proof. |
| CI/review/Trello before closure | REMAINING: exact edd6bf5 green, merged baseline batch16 green, latest synchronized branch requires exact CI/review; PR49 old feature head is stale | Supervisor + ADM: reconcile PR description against serial evidence, create/review appropriate actual integration diff, update Trello; do not close incomplete issue. |

## Serial activation order (proposal; no operation enabled by this record)

1. Freeze exact qualified baseline plus current main, verify historical migration bytes and schema upgrade on real PostgreSQL; retain migrations and shared bundle owner. No concurrent generation or rewriting history.
2. Candidate independently separable reads: CAP listCategories (separate from updateVehicle if not accepted), ENG-02 listNotifications/readNotification (no push worker required). Confirm exact policy, original journey and existing registration preflight; do not map grouped unqualified writes. Keep listPricing unchanged.
3. Qualify actual CAP/ID-02 review, zone and identity authorities before dependent fleet/MAP/PRC; then qualified catalog/promotion/referral/support reads and writes separately. TRP/DSP/FIN actual domain and durable ownership before trip, settlement, reporting aggregate/forecast or event operations.
4. Before each approved increment, reserve canonical generator and regenerated paths as necessary; explicitly add typed 503 only for verified unavailable paths and regenerate/check both clients. In one serial commit register exact required services and only accepted Program endpoints, synchronize manifest/OpenAPI via canonical generation, test registered route set and negative unselected routes, migrations, real data and original widgets. No implicit worker or gateway activation.
5. Original shared runtime: **HANDOFF COMPLETE** — supervisor approval [#7683817684](https://github.com/ameenalqershi/nuqla/issues/21#issuecomment-7683817684), exact PRC recipient acknowledgment [#7683904753](https://github.com/ameenalqershi/nuqla/issues/21#issuecomment-7683904753), donor pin edd6bf5 and recipient 5079a50 (byte-identical paths), CAS b09ccb2c77de27a18d816aafc117db29efe0aa7b. Only app_dependencies.dart and original_design_runtime.dart transferred to PRC #11; ADM retains control test, reporting controllers and backend shared bundle. Next MAP then ENG-02 only with separate qualified pin/ack/approval. Preserve Control-01 and session invalidation.

Reference: issues #9, #10, #11, #19, #20, #21; supervisor closure directive on #21 (2026-12-14 00:24Z).

## Dependency-first closure requests (14 Dec)

Supervisor directive [#7683865912](https://github.com/ameenalqershi/nuqla/issues/21#issuecomment-7683865912). The following seven issues are open and unassigned at inspection; actual named owners and approved policies are required. These are interface requests, not an assignment or implementation claim. They complement, rather than replace, each operation gate above.

| Owning issue / request | Consuming operation(s) / required authority | Evidence and acceptance |
|---|---|---|
| [#5 ID-02](https://github.com/ameenalqershi/nuqla/issues/5#issuecomment-7683941593) | All ADM reads/exports; scoped fleet, zones, locations and support. IReportDataScope, IFleetVehicleReadAuthority, IZoneAdministrationAuthority, ICaptainLocationAuthority, ISupportReportingScope | Persisted actor/session/operation/resource scope, explicit default city and absent-filter policy; IDOR, revoked scope, mid-read revision and independent approval tests. |
| [#8 CAP-01](https://github.com/ameenalqershi/nuqla/issues/8#issuecomment-7683942069) | setAvailability/setHomewardMode/reviewVehicle, quoteFare/quoteFareOptions, getDashboard/getCaptainReport; IFleetReviewEvidenceSource | Actual unexpired reviews, exact captain/vehicle/category/version, revocation and no dispatch before approval. |
| [#12 DSP-01](https://github.com/ameenalqershi/nuqla/issues/12#issuecomment-7683942599) | getFleetSnapshot/getDemandMap/getDashboard/getDemandForecast/getCaptainReport; IFleetDemandAuthority, IFleetReportingAggregateAuthority, offer and assignment facts | Durable offer/assignment history, one accepted assignment, exact complete zone cohort, same-count changed revision; approve TTL and denominators. |
| [#13 TRP-01](https://github.com/ameenalqershi/nuqla/issues/13#issuecomment-7683943074) | getTripReport, dashboards, report rows/exports, rider and captain summaries, trip tracking/support/coupons/incentives; ITripReportSource, IDashboardReportSource, ITripTrackingAuthority, ISupportTripAuthority, IRiderCouponTripFactsSource, IIncentiveTripSource | Actual trip state and participants, UTC intervals, immutable revision, finance final fare, verified quote/coupon/assignment transaction, scope and race tests. |
| [#16 PAY-01](https://github.com/ameenalqershi/nuqla/issues/16#issuecomment-7683943564) | FIN settlement, incentive ledger, getRevenueReport/getPaymentReport/getDashboard | Real double-entry posted ledger, balance, holds, reversals, idempotency and rollback; explicit approved currency/funding/refund policy. Coordinate PAY-02 #17. |
| [#18 FIN-01](https://github.com/ameenalqershi/nuqla/issues/18#issuecomment-7683944056) | getRevenueReport/getPaymentReport/getTripReport/getDashboard/queryReport/createExport; IOperationalReportSource, ITripReportSource, IDashboardReportSource, IIncentiveLedger | Actual finalized ledger facts, complete currency/interval/scope and revision; payment outcomes, refunds, reconciliation, same-count changes and atomic settlement tests. |
| [#32 OPS-01](https://github.com/ameenalqershi/nuqla/issues/32#issuecomment-7683944565) | Maps/fare/promotion/support/report deployment, ForecastPolicy, private gateway/storage and PDF | Owner decisions for country/currency, timezone, fares, eligibility, complaint classification, privacy, provider sandbox, forecast assumptions, export expiry/retention and licensed Arabic PDF or explicit unsupported format. No secrets in issue comments. |

Qualification status: baseline16 8cba01c remains published and green. Exact ADM 6182e71 (21 explicit typed 503 contracts) and b10e100 (immutable validated report page + authorization regression) both 8/8 green. Batch17 810c367 is 7/8: backend compilation failed on SupportPersistenceTests.cs:169 xUnit2031, 3989 unit tests passed before integration compilation failed. [CI evidence](https://github.com/ameenalqershi/nuqla/actions/runs/49186726649/job/151312038458); reported to [ENG-02](https://github.com/ameenalqershi/nuqla/issues/20#issuecomment-7683949435) and supervisor. Do not adopt until corrected and published. No activation or closure change: 56 operations, 1 existing, 4 remaining candidates, 51 blocked. Prioritize GET-only listCategories and recipient inbox pair separately; updateVehicle remains independent.

## Bounded cross-agent acceptance review (14 Dec, after runtime handoff)

This is evidence for the next supervised increment, not production approval.

- CAP [b2e5bd2](https://github.com/ameenalqershi/nuqla/commit/b2e5bd2) reports 16/16 checks green and 3,989 unit +467 PostgreSQL integration tests, no failures/skips ([owner evidence](https://github.com/ameenalqershi/nuqla/issues/21#issuecomment-7684101839)). Independently read FleetEndpoints.cs and FleetCatalogHttpTests.ReadOnlyCatalogUsesLiveSessionsAndLeavesUnselectedWritesUnavailable at the pinned tree: AddFleetCatalog registers the real context-backed stores and service; MapFleetCategoryCatalog maps only GET, unlike MapFleetCatalog which also maps the PUT. The test creates a separate real migrated database, verifies anonymous401, captain/rider enabled-only, control with permission sees both categories, denied control403, permission revocation403, own/category/review writes404, and unchanged database. This supports bounded backend acceptance; the test host is not the default production host. No own-vehicle version or approval requirement is inferred for catalog read.
- Exact original listCategories screenOperationIds (from canonical screen-field-action-audit.json): rider-02, captain-25, control-03/11/13/36/58/59/62/65. Coordinate with runtime owner PRC and CAP. Select a real catalog consumer and verify authorized rows, pagination/selection by exact returned category ID, loading/empty/failure/revocation, unchanged layout, and that disabled categories cannot be chosen by riders/captains. Do not infer category IDs from labels or qualification-only configuration. Retain all unselected mutations disabled. Before Program/manifest change obtain supervisor explicit operation approval and verify default-host route isolation/migrations and original-screen acceptance.
- PRC [99b33f4](https://github.com/ameenalqershi/nuqla/commit/99b33f4) 16/16 green. Independently reviewed diff from donor edd6bf5: opt-in RiderFareQualification and rider-only controllers added, existing Control dashboard binding and session invalidation preserved. [Exact control CI](https://github.com/ameenalqershi/nuqla/actions/runs/49187902340/job/151315865040) reports all three original_runtime_test.dart tests passed, including restored session + returned dashboard values and default-off/no-permission behavior. This qualifies the ADM regression at this pin, not complete rider/provider acceptance or formal handoff to MAP; QA review of rider lifecycle remains separate.
- MAP [0c587c1](https://github.com/ameenalqershi/nuqla/commit/0c587c156293037526192069d6151fdfdcf80a01) reports 31 local Flutter tests passed for confirmed pickup (including four new cases), explicit returned canonical point and address confirmation, live session and reset fence. Integration requires actual selected point and approved map provider; runtime owner retains responsibility until approved handoff. ENG02 [338906f](https://github.com/ameenalqershi/nuqla/commit/338906f) reports 11 local inbox tests passed including queued session transition fence. These owner-reported latest increments require exact combined CI; do not activate them on this basis.
- ADM 208cde9 is 8/8 green; canonical getMapContext 503 maps_unavailable added in response to qualified MAP b4e85fd evidence, now 22 explicit typed 503 responses. PRC joint 36cbdfb is 8/8 green (owner reports 3990 unit +490 PostgreSQL tests), includes corrected ENG02/QA and prior ADM contract. It is not the supervisor-published baseline; batch17 remains failed. Preserve baseline16 until exact next promotion. No new dependency owner or activation authorization observed. All 56 operation statuses remain unchanged.
