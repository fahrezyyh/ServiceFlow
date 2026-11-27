# Security notes

ServiceFlow's development configuration binds SQL Server and both local application ports to loopback. Angular proxies relative API paths. The Docker profile uses an Nginx reverse proxy over its private network. Development HTTP and SQL certificate trust shortcuts are appropriate for the local demo profile. External deployment needs HTTPS and a trusted SQL Server certificate.

ASP.NET Core Identity handles hashing with its built-in password hasher. The API enforces unique email, 12-character minimum passwords, per-account lockout, and a fixed-window login request limit per remote address. JWTs use HS256 with a generated signing key, issuer, audience, lifetime, and session validation. Every authenticated request checks the session and the user's active flag and security stamp. Logout revokes the session. Angular keeps the bearer token in memory. Refreshing the browser requires signing in again.

CORS permits the configured origin list and expected HTTP headers and methods. Controllers require authorization, apply role gates, and pass actor identity to scoped application queries. Audit history is read-only through the API. Application audit writes record selected metadata and omit password, token, password hash, and credentials. EF queries are parameterized, sensitive EF logging is disabled, and generic failures expose a minimal Problem Details body. API responses declare no-store caching. JWTs and passwords are supplied through environment configuration and `.env` is ignored.

The local SQL administrator account is used for development startup migrations and isolated integration database provisioning. An external deployment needs separate migration and limited runtime database principals, secret rotation, a privileged administrator recovery process, retention policies, trusted proxy and logging configuration, and security testing for its deployment environment. The demo accounts share a generated password intended for the local demo database. Persistent JWT sessions are revocable and currently have no scheduled purge.

## v1.0.0 dependency review

- NuGet reported zero known vulnerable direct or transitive packages across six projects when queried with the host's TLS credentials. An earlier restricted run could not reach the feed.
- The production npm audit reported zero vulnerabilities. The full npm audit reported 16 moderate development dependency entries traced to two advisories in Angular CLI's dependency tree. The final Nginx image serves static assets and does not ship the Node build toolchain. [glob advisory](https://github.com/advisories/GHSA-3g3m-2fjr-6pw4) · [minimatch advisory](https://github.com/advisories/GHSA-g3hv-75wg-m249)
- Release file checks found no matching local credential values, private-key blocks, or common token signatures. Git exclusions cover local environment files, caches, dependencies, build outputs, backups, logs, and browser profiles.
- The release review examined password handling, token lifetime and revocation, record scoping, role enforcement, database queries, and audit contents. It covered source and package advisories for this local portfolio build.
