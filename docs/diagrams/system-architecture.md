# System architecture

```mermaid
flowchart LR
    Browser[Angular and Angular Material] -->|Relative HTTP requests| Proxy[Nginx or Angular development proxy]
    Proxy --> API[ASP.NET Core REST API]
    API --> Authentication[ASP.NET Core Identity and JWT session checks]
    API --> Application[Application use cases]
    Worker[SLA hosted worker] --> Application
    Application --> Domain[Domain workflow rules and SLA calculations]
    Application --> Ports[IStore and IPeople]
    EF[Infrastructure and EF Core] -. implements .-> Ports
    Authentication --> EF
    EF --> SQL[(SQL Server 2022)]
```

Readiness checks SQL connectivity. Development Swagger exposes the OpenAPI document. The worker and API share the application layer and use scoped EF contexts. See the [architecture notes](../SYSTEM_ARCHITECTURE.md).
