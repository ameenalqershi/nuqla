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

## Coverage

The 11 tests reuse `IdentityTestHost`, real migrations, production services and
canonical HTTP routes. Only the existing test SMS sender and clock are
substituted. Persisted state is inspected from fresh database scopes.

| Cases | Observable invariant |
| --- | --- |
| Access expiry | Access works one microsecond before expiry, fails at equality, and a valid refresh restores access. |
| Refresh expiry | Refresh works one microsecond before expiry; at equality it creates no replacement and does not consume the expired token. |
| Suspended account | All existing logins, refresh attempts and a newly verified OTP fail; another account remains usable. |
| Token separation | An access token cannot refresh, a refresh token cannot authorize, and failed interchange attempts do not invalidate the legitimate session. |
| Current control permissions | Persisted permission replacement/removal is observed by an existing session even in a previously used service scope; refreshed transport carries current permissions. |
| Concurrent refresh | Exactly one request rotates; replay revokes that family, including the replacement, while another login for the same account remains valid. |
| Ancestor replay | Replaying a token two generations old revokes all descendants without revoking a separate family for the same account. |
| Durable logout | A fresh application host rejects every token in the logged-out family; an independent login survives. |
| Expiry while blocked | A refresh that expires while waiting for the PostgreSQL family lock is rejected after acquiring it. |
| Logout first | When logout acquires the family lock before refresh, no replacement is issued. |
| Refresh first | When refresh acquires the family lock before logout, the replacement is also revoked. |

The last three cases hold the real advisory lock and observe
`pg_blocking_pids` before releasing it. Both logout/refresh orders are forced;
fixed sleeps and scheduler luck do not establish the race. The test database
user must be able to observe its own sessions, as the existing CI user can.

The control-permission case exercises the real application authority and
PostgreSQL directly, because main has no implemented control business endpoint.
It does not claim HTTP enforcement for future control routes. The remaining
cases use the canonical OTP, refresh, logout and profile routes. Error responses
must match the strict `Problem` contract, carry the expected machine code and
trace ID, and disable caching.

## Reproduction

Use .NET 10 and an isolated PostgreSQL 17 database whose name ends in `_test`, as
described in `docs/development.md`. Set `NUQLA_TEST_POSTGRES` to its connection
string and `NUQLA_REQUIRE_POSTGRES=1` so missing database configuration cannot
silently skip these tests.

```sh
dotnet test backend/tests/Nuqla.IntegrationTests --configuration Release \
  --filter FullyQualifiedName~Nuqla.IntegrationTests.Security
```

## Validation and limits

Local validation used .NET SDK 10.0.405 and PostgreSQL 17. The targeted suite
passed all 11 tests; the full solution passed 3,866 unit and 32 integration tests,
with zero failures or skips. The original-design, contract and screen audit
guards passed, retaining all 188 original screens. Remote CI results are recorded
with the tested commit in [PR #51](https://github.com/ameenalqershi/nuqla/pull/51).

Existing CI discovers the new tests automatically. This increment changes no
production service, route, generated model, migration or Flutter file. Financial
invariants, provider failure recovery, load qualification, unimplemented routes
and independent review remain separate acceptance work for QA-01; this result
does not close the issue or qualify the other active feature branches.
