# QA-01: session security qualification

This increment qualifies the existing identity/session authority on `main` through
the real ASP.NET Core pipeline and an isolated PostgreSQL database. It is part of
[QA-01 #29](https://github.com/ameenalqershi/nuqla/issues/29), not completion of the
cross-cutting security, financial, load or recovery backlog.

## Reserved scope

- Agent: `qa01-session-agent-20261213-71af`.
- Branch: `feature/qa01-session-security-71af`, based on `559eb547`.
- Atomic reservation: `0188e254cb4c97b39ca67fd9bdc708d723c21f89`.
- Files: `backend/tests/Nuqla.IntegrationTests/Security/` and this document.

## Qualification plan

Exercise access and refresh expiration boundaries, account suspension, concurrent
refresh/replay, logout and independent session-family isolation. Check persisted
state from fresh database scopes and verify that existing administrative sessions
read current permissions. Reuse `IdentityTestHost`, real migrations, production
services and canonical HTTP routes. Only the existing test SMS sender and clock
are substituted. No alternate endpoints or UI are part of the tests.

## Reproduction

Use .NET 10 and an isolated PostgreSQL 17 database whose name ends in `_test`, as
described in `docs/development.md`. Set `NUQLA_TEST_POSTGRES` to its connection
string and `NUQLA_REQUIRE_POSTGRES=1` so missing database configuration cannot
silently skip these tests.

```sh
dotnet test backend/tests/Nuqla.IntegrationTests --configuration Release \
  --filter FullyQualifiedName~Nuqla.IntegrationTests.Security
```

Validation results will be recorded after implementation. Existing project CI
discovers the new tests automatically; no CI, migration or contract changes are
needed for this increment.
