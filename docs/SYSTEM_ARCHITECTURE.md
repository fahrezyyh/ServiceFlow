# System architecture

See the [portfolio architecture diagram](diagrams/system-architecture.md) for the runtime and dependency view.

```mermaid
flowchart LR
    Browser["Angular workspace"] -->|Relative REST requests| Proxy["Angular development proxy or Nginx"]
    Proxy --> API["ASP.NET Core controllers"]
    API --> Identity["Identity and JWT sessions"]
    API --> App["Application use cases and DTOs"]
    App --> Domain["C# workflow rules and SLA math"]
    App --> Store["IStore and IPeople contracts"]
    Store -. implemented by .-> EF["EF Core SQL Server adapter"]
    Identity --> EF
    Worker["SLA BackgroundService"] --> App
    EF --> DB[("SQL Server 2022")]
```

[Workflow.cs](../backend/ServiceFlow.Domain/Workflow.cs) contains workflow rules and calculations. [Operations.cs](../backend/ServiceFlow.Application/Operations.cs) and its partial classes coordinate queries and writes behind persistence interfaces. [ServiceFlowDb.cs](../backend/ServiceFlow.Infrastructure/ServiceFlowDb.cs) owns SQL mappings and implements the store. [Program.cs](../backend/ServiceFlow.Api/Program.cs) composes dependencies, HTTP middleware, JWT validation, and health routes. Angular pages call relative API URLs through [api.ts](../frontend/serviceflow-web/src/api.ts).

Each HTTP request uses a scoped EF context. A worker iteration uses an isolated scope per ticket so an optimistic conflict leaves subsequent work usable. One relational write commits each workflow state change together with its history and outgoing in-app notifications. Identity provisioning and role updates span multiple Identity calls and use explicit transactions.

Readiness checks connectivity. Startup can run migrations and initialize roles when configured. The application runs as one API process plus the Angular client and SQL Server.
