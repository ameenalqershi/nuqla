# Local development

PostgreSQL 17 and .NET SDK 10 are required. Flutter 3.44.0 supplies Dart 3.12.
See `infra/docker/README.md` to create an isolated database. Configure:

- `ConnectionStrings__Nuqla`: PostgreSQL connection string.
- `ASPNETCORE_ENVIRONMENT=Development` for experimental SMS only.
- `Sms__Provider=Development` and `Sms__OutboxDirectory`: private absolute directory outside any web root.
- `Identity__OtpHashKey`: random secret of at least 32 bytes, retained across restarts.
- `Identity__KeyDirectory`: protected persistent Data Protection key directory.

Run `dotnet run --project backend/src/Nuqla.Api -- --migrate`, then
`dotnet run --project backend/src/Nuqla.Api -- --urls http://0.0.0.0:3000`.
Development SMS writes a private JSON file named after the returned challenge ID;
read its `code` to test the OTP screen. It is never exposed by an HTTP route.
Remove expired test messages after testing. Production refuses the experimental
sender; `Sms__Provider=Twilio` selects the real one. Every production key is
described in `docs/KEYS.ar.md`.

Provision an administrator explicitly using `Bootstrap__Email`,
`Bootstrap__Password` (14+ characters), and `Bootstrap__TotpSecret` (base32,
160+ bits), then run `--bootstrap-admin`. Add the same secret to a TOTP app.
Unset bootstrap secrets afterwards. Existing accounts are never overwritten.

Each app uses the real runtime by default. Run with
`--dart-define=NUQLA_API_URL=https://your-api-host` (Android emulator local API:
`http://10.0.2.2:3000`). Nonlocal HTTP is rejected. Sessions use platform secure
storage. `--dart-define=NUQLA_REVIEW_MODE=true` selects the existing design review
catalog instead. Review navigation is not evidence of API integration.

Tests: `dotnet test backend/Nuqla.sln`; set `NUQLA_TEST_POSTGRES` to an isolated
`*_test` database and `NUQLA_REQUIRE_POSTGRES=1` to require database tests.
Run `flutter test` in `packages/nuqla_app` and each app, and `dart test` in
`packages/nuqla_api_client`. Live client identity tests additionally require
`NUQLA_TEST_API_URI` and `NUQLA_TEST_SMS_OUTBOX`.
