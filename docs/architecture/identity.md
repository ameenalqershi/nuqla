# Identity and profile implementation

`Nuqla.Api/Identity` owns HTTP and bearer authentication. Application services
separate OTP, session rotation, administrative login and profile changes.
Domain entities own state transitions; infrastructure owns PostgreSQL mappings,
cryptography and the replaceable `IOtpSender` adapter. `Program.cs` only composes
middleware, routes and explicit maintenance commands. Generated C# and Dart DTOs
have one model per file and retain the same wire contract.

Bearer tokens are opaque, cryptographically random session references. Only their
SHA-256 digests are persisted. This replaces the initial proposed JWT mechanism:
every request checks current session and account state, so logout and suspension
can revoke access immediately. Access lifetime is 15 minutes; refresh lifetime is
30 days. Refresh rotates both tokens under a PostgreSQL family lock. Reuse revokes
the entire family, including a concurrent replacement.

OTP accepts Yemeni mobile numbers, expires after five minutes, allows five
attempts, imposes a 60-second resend delay and five sends per phone per hour.
Attempts and consumption are durable; replacement challenges invalidate old
ones. Hashing uses HMAC-SHA256 with a configured server key. IP throttling is
additional protection, not the authority for phone quotas. Configure trusted
proxies explicitly before deploying behind a reverse proxy; no forwarded IP is
implicitly trusted.

Administrators are provisioned through `--bootstrap-admin`, never through public
OTP registration. Passwords use salted PBKDF2-SHA512 (210,000 iterations); login
requires a fresh RFC 6238 TOTP. The TOTP secret is protected with ASP.NET Data
Protection. Persist and secure the key directory across deploys. Five failed
logins lock the credential for 15 minutes. Per-operation control permissions
come from the versioned contract and are checked in addition to the role.

Implemented operations are enumerated in `docs/contracts/implemented-operations.json`
and tested against registered runtime routes. Profile updates require If-Match;
preferences are limited to supported languages and cash-compatible options.
The other proposed operations remain pending and are not represented as working.
