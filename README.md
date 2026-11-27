# ServiceFlow

**ServiceFlow** is an independent, AI-assisted Backend Engineering portfolio project by Fahrezy H. It models an IT service desk using .NET 10, EF Core, ASP.NET Core Identity, SQL Server 2022 Developer Edition, Angular, and Angular Material.

The workspace covers incident and request intake, engineer assignment, service level tracking, approval and execution of changes, operational reporting, notifications, and audit history.

[Application screenshots](docs/screenshots/README.md) · [Architecture and workflow diagrams](docs/diagrams/README.md) · [Portfolio case study](docs/portfolio/PORTFOLIO_CASE_STUDY.md) · [Changelog](CHANGELOG.md)

## Run locally

Use Windows PowerShell 5.1 with .NET SDK 10, Node 24, Docker Desktop, and a running Docker engine. Review the Microsoft SQL Server license terms before passing the EULA option. The initializer generates local secrets in the ignored `.env` file and preserves an existing file.

```powershell
node scripts/initialize-local.cjs --accept-sql-server-eula
docker compose up -d --wait sql
node scripts/local.cjs api
```

In a second terminal, run

```powershell
Set-Location frontend/serviceflow-web
npm.cmd ci --cache ../../.local/npm
npm.cmd start
```

Open [the web workspace](http://localhost:4200). Sign in using the administrator email and password in your local `.env`. The API listens at [localhost:5080](http://localhost:5080/health), [database readiness](http://localhost:5080/health/ready) checks SQL connectivity, and [Swagger UI](http://localhost:5080/swagger/index.html) is available in Development.

Stop the API and Angular with Ctrl+C in their terminals. From the root, run `docker compose stop sql` to stop SQL Server and retain its volume. Use the [deployment guide](docs/DEPLOYMENT_GUIDE.md) for the full container profile.

### Demonstration data

Open [ServiceFlow](http://localhost:4200) with either the local development servers or the Docker app profile running.

| Role | Sign-in email | Credential in the workspace's ignored `.env` |
|---|---|---|
| Administrator | `SERVICEFLOW_ADMIN_EMAIL` | `SERVICEFLOW_ADMIN_PASSWORD` |
| Requester | `requester@demo.example.test` | `SERVICEFLOW_DEMO_PASSWORD` |
| Support engineer | `engineer@demo.example.test` | `SERVICEFLOW_DEMO_PASSWORD` |
| Approver | `approver@demo.example.test` | `SERVICEFLOW_DEMO_PASSWORD` |
| Manager | `manager@demo.example.test` | `SERVICEFLOW_DEMO_PASSWORD` |

For a fresh installation, run `node scripts/initialize-local.cjs --enable-demo` after creating `.env`. Then restart the host Development API or run `docker compose --profile app up -d --no-deps api` to apply the new settings to the API container. Set `SERVICEFLOW_DEMO=false` and apply the settings again to disable future seeding. Seeded accounts and records persist.

### Verification

From the root, run `node scripts/local.cjs test` while SQL Server is healthy. SQL integration tests create and tear down a unique test database. See the [test report](docs/TEST_REPORT.md) for executed results.

## Documentation

- [Requirements](docs/PROJECT_REQUIREMENTS.md) · [Architecture](docs/SYSTEM_ARCHITECTURE.md) · [Database design](docs/DATABASE_DESIGN.md)
- [Business rules and SLA formulas](docs/BUSINESS_RULES.md) · [API reference](docs/API_REFERENCE.md) · [Security notes](docs/SECURITY_NOTES.md)
- [Deployment guide](docs/DEPLOYMENT_GUIDE.md) · [Roadmap](docs/DEVELOPMENT_ROADMAP.md) · [Progress](docs/PROJECT_PROGRESS.md)
- [Learning notes](docs/LEARNING_NOTES.md) · [Interview preparation](docs/INTERVIEW_PREPARATION.md)
- [Final implementation report](docs/FINAL_IMPLEMENTATION_REPORT.md)
