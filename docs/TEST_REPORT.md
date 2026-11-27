# Test report

## v1.0.0 release verification

Executed November 27, 2026 with .NET SDK 10.0.404, Node 24.17.0, npm 11.13.0, Chromium, and SQL Server 2022 Developer Edition.

| Check | Result |
|---|---|
| Final .NET Release regression | 19 domain and 7 SQL integration tests passed. Zero failed or skipped. |
| Final Chromium workflow | Passed sign-in, role-specific navigation, ticket assignment and resolution, SLA pause/resume, designated change approval, notifications, reports, audit, users, and mobile navigation. Writes went to `ServiceFlow_Portfolio`. |
| Chromium presentation | Captured ten desktop and two mobile screens. Checked page-width containment and observed the updated SLA labels on seeded records. |
| Angular production build in Docker | Passed. Initial bundle 545.78 kB, estimated transfer size 127.98 kB. |
| Updated Docker web deployment | Direct and proxied readiness returned HTTP 200. The release JavaScript and Angular deep link loaded. Manager login, user-management authorization, and logout revocation passed through Nginx. The SQL Server and n8n volumes remained present. |
| OpenAPI | The running API exposed 31 distinct paths and 37 operations. |
| Dependency advisories | Zero known NuGet findings and zero production npm findings. Full npm audit flagged 16 moderate dev-only entries. |

The final regression used `node scripts/local.cjs test -c Release --no-build --no-restore` with verified Release binaries. A concurrent build retry had hit a Windows executable lock from the temporary screenshot API. The release changes affect Angular presentation and local tooling. The backend source is unchanged from the verified Release build.

## Prior implementation verification

The earlier verification on November 27, 2026 used the relocated Windows PowerShell 5.1 workspace, .NET SDK 10.0.404, Node 24.17.0, npm 11.13.0, and SQL Server 2022 Developer Edition in Docker.

| Check | Executed result |
|---|---|
| Backend Release solution build | Succeeded with 0 warnings and 0 errors. |
| Domain tests | 19 passed, 0 failed, 0 skipped. |
| SQL Server integration tests | 7 passed, 0 failed, 0 skipped. |
| EF migration consistency | `has-pending-model-changes` reported that the model matches the latest migration. |
| EF catalog lookups | SQL-backed ticket creation, assignment, and change creation exercised category, support-group, and service ID predicates. |
| SQL Server Compose | Existing container was healthy on loopback. The preserved `ServiceFlow` database had both migrations, 5 users, 4 tickets, and 2 changes. |
| Angular production build | Succeeded using the relocated installation. Initial bundles totaled 545.63 kB, with an estimated transfer size of 127.77 kB. |
| Production npm audit | `npm.cmd audit --omit=dev` reported 0 vulnerabilities. |
| Chromium workflow smoke test | Passed on the separate `ServiceFlow_BrowserSmoke_Relocated` database. Covered authentication, dashboard, ticket lifecycle, notifications, SLA pause and resume, change approval, reports, audit, user management, and mobile navigation. |
| Docker app images and startup | API and web images built and started. Direct and Nginx-proxied liveness and SQL readiness returned HTTP 200. Angular assets and deep-link routing loaded. |
| OpenAPI | All 31 path entries and their HTTP methods matched the [API reference](API_REFERENCE.md). |
| Deployed accounts and browser | Administrator and the four demo accounts authenticated with their expected roles and rejected the revoked token after logout. Chromium passed manager sign-in, dashboard rendering, and sign-out against the Docker web container. |

The integration suite creates a `ServiceFlow_Test_` database per fixture, applies both migrations, then drops that generated test database. It exercised login and logout, bearer revocation after deactivation, protected roles and ownership, parallel ticket numbers, ticket persistence and audit, SLA pause and resumption, policy snapshot preservation, real hosted worker persistence and deduplication, risk assessment, change approval, validation, and rollback evidence.

## Reproduce

Run `node scripts/local.cjs test -c Release` from the root. For the frontend, run `npm.cmd run build` and `npm.cmd audit --omit=dev --cache ../../.local/npm` from `frontend/serviceflow-web`. Install with `npm.cmd ci --cache ../../.local/npm` when starting from a fresh checkout.

The [browser smoke script](../scripts/browser-smoke.cjs) uses an installed Chromium browser and requires opt-in demo users. To isolate browser writes, set `$env:SERVICEFLOW_DEVELOPMENT_DATABASE = 'ServiceFlow_BrowserSmoke'` in the host API terminal before starting it. If the Docker app profile already occupies the default ports, stop its API and web services first or use alternate host ports, an Angular proxy targeting the alternate API, and `SERVICEFLOW_WEB_URL` pointing to Angular. Configure `SERVICEFLOW_CHROMIUM` with the installed browser path if neither Chrome nor Edge is found in its usual Windows location.

```powershell
node scripts/initialize-local.cjs --enable-demo
npm.cmd install --prefix .local/browser --no-save --no-fund --cache .local/npm playwright-core@1.65.1
node scripts/browser-smoke.cjs
```
