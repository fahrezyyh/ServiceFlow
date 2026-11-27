# Deployment guide

Use the [README](../README.md) for the local Windows development workflow. The npm executable is `npm.cmd` in Windows PowerShell 5.1. The Node scripts keep dependency caches in the workspace for the supported local runs and require no policy changes.

## Docker app profile

Review the SQL Server EULA before first initialization. Stop any host API and Angular processes occupying ports 5080 or 4200. From the repository root run the following.

```powershell
node scripts/initialize-local.cjs --accept-sql-server-eula
docker compose --profile app up -d --build
docker compose --profile app ps
Invoke-RestMethod http://localhost:5080/health/ready
```

The API applies EF migrations and initializes roles and the bootstrapped administrator. If SQL has just become healthy, allow startup to complete. Inspect `docker compose --profile app logs api web` for errors. The web UI is at [localhost:4200](http://localhost:4200), the API at [localhost:5080](http://localhost:5080/health), and Development Swagger at [localhost:5080/swagger](http://localhost:5080/swagger/index.html).

### Deploy against an existing SQL container

If the existing ServiceFlow SQL container is running and healthy, keep the same Compose project name and `.env` credentials. Build and start only the application services from the relocated repository root.

```powershell
docker compose --profile app ps sql
docker compose --profile app build api web
docker compose --profile app up -d --no-deps --no-build api web
Invoke-RestMethod http://localhost:5080/health/ready -TimeoutSec 8
Invoke-RestMethod http://localhost:4200/health/ready -TimeoutSec 8
```

The second readiness URL checks the Nginx-to-API proxy and SQL connectivity together. The [demo sign-in table](../README.md#demonstration-data) lists the accounts and the names of their local credential settings.

### Isolate portfolio captures and workflow checks

Use the running SQL service with an alternate Development database and ports. Enable demo seeding before starting the alternate API. Run these commands from the repository root in the API terminal.

```powershell
node scripts/initialize-local.cjs --enable-demo
$env:SERVICEFLOW_DEVELOPMENT_DATABASE = 'ServiceFlow_Portfolio'
$env:SERVICEFLOW_API_URL = 'http://localhost:5081'
node scripts/local.cjs api
```

In a second terminal, install the optional browser tool in the ignored local directory, create an alternate Angular proxy, and start Angular.

```powershell
npm.cmd install --prefix .local/browser --no-save --no-fund --cache .local/npm playwright-core@1.65.1
'{"/api/**":{"target":"http://localhost:5081","secure":false},"/health/**":{"target":"http://localhost:5081","secure":false}}' |
  Set-Content .local/browser/proxy-portfolio.json -Encoding ascii
Set-Location frontend/serviceflow-web
npm.cmd ci --cache ../../.local/npm
npm.cmd start -- --port 4201 --proxy-config ../../.local/browser/proxy-portfolio.json
```

In a third terminal at the repository root, capture the seeded pages and then run workflow smoke tests. The screenshot helper expects a synthetic administrator email ending in `.test`.

```powershell
$env:SERVICEFLOW_WEB_URL = 'http://localhost:4201'
$env:SERVICEFLOW_API_URL = 'http://localhost:5081'
node scripts/portfolio-screenshots.cjs
node scripts/browser-smoke.cjs
```

### Relocate a Windows checkout

The Compose and local scripts resolve source locations from the repository root. NuGet's generated restore metadata records absolute paths. Refresh that metadata from the new root and reuse the copied cache.

```powershell
$env:DOTNET_CLI_HOME = Join-Path $PWD '.local/dotnet'
$env:NUGET_PACKAGES = Join-Path $PWD '.local/nuget'
dotnet restore ServiceFlow.slnx --force
```

Compose stores the creation directory in container labels. A running SQL container can retain the previous checkout directory in its labels while the new application containers join the same Compose network.

### Stop the stack

Use `docker compose --profile app stop` to stop the stack while preserving the SQL volume. Manage backup and restoration separately. Choose the SQL Developer Edition license only for development and testing. [SQL Server container documentation](https://learn.microsoft.com/sql/linux/sql-server-linux-docker-container-deployment?view=sql-server-ver17)

## Configuration

| Setting | Purpose |
|---|---|
| `MSSQL_SA_PASSWORD` | SQL local credential, read from the ignored environment file. |
| `SERVICEFLOW_JWT_KEY` | Maps to `Jwt__Key`. Generate a high-entropy value of at least 32 bytes. |
| `SERVICEFLOW_ADMIN_EMAIL`, `SERVICEFLOW_ADMIN_PASSWORD` | First administrator provisioning. A database with an existing account keeps its password. |
| `SERVICEFLOW_DEMO`, `SERVICEFLOW_DEMO_PASSWORD` | Optional Development-only demo seed. |
| `ConnectionStrings__ServiceFlow` or `Sql__Host`, `Sql__Password` | API SQL connection. The Compose profile builds the connection from SQL settings. |
| `Database__Initialize` | Startup migrations, Identity roles, and optional bootstrap. |
| `Sla__IntervalSeconds` | Worker interval, default 60 seconds. |
| `Jwt__Minutes` | Session and token lifetime, default 30 minutes. |
| `Cors__Origins__0` | First allowed browser origin for direct cross-origin requests. |

CI builds both projects and runs xUnit domain tests. SQL integration runs in the opt-in job when the repository variable `SERVICEFLOW_ACCEPT_SQL_SERVER_EULA` is exactly `Y`. The job creates fresh credentials and a dedicated SQL database for tests.
