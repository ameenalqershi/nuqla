# API v1 contract baseline
- openapi.v1.json: proposed request/response schemas, operation IDs, roles, headers, paths.
- screen-traceability.json: Figma screen IDs, work items and candidate operation IDs (not runtime integration evidence).
- C# records: backend/src/Nuqla.Contracts/V1Contracts.cs.
- Dart models/client: packages/nuqla_api_client/lib.
Regenerate: node tools/generate-contracts.mjs && node tools/generate-dart-client.mjs && node tools/bind-screens.mjs.
Only /api/v1/health is currently implemented. JSON schema constraints, string-enum enforcement, resource authorization, provider callbacks, realtime event payloads and operation-specific domain/error semantics must be finalized in CON-01 and feature cards. The server must calculate monetary amounts and validate any displayed/echoed client amount; never trust a client price. The proposed contract is not a claim of 100% integration.

Screen-specific bindings are proposed for 181 screens; seven are local UI states. Screen 50 Captain (ratings) requires a dedicated received-ratings endpoint beyond the current trip-history candidate; validate each control, query/filter and action with the screen before closing its work item.
