# Learning notes

| Concept | How ServiceFlow uses it |
|---|---|
| C# fundamentals | [Workflow.cs](../backend/ServiceFlow.Domain/Workflow.cs) uses enums for finite states, nullable timestamps for incomplete milestones, pattern matching for transitions, and records for activity rows. |
| Object-oriented programming | [Ticket.Move and TicketSla](../backend/ServiceFlow.Domain/Workflow.cs) group state with behavior. Ticket transitions update relevant dates and require evidence before resolution. |
| ASP.NET Core Web API | [ApiControllers.cs](../backend/ServiceFlow.Api/ApiControllers.cs) binds JSON and route values, uses data annotations for validation, and returns typed responses. |
| Dependency injection | [Program.cs](../backend/ServiceFlow.Api/Program.cs) registers the scoped database and application services and supplies a singleton clock. Constructor injection makes the use case dependencies visible. |
| Entity Framework Core | [ServiceFlowDb.cs](../backend/ServiceFlow.Infrastructure/ServiceFlowDb.cs) maps entities, row versions, indexes, and relationships. Generated migrations record schema changes in source control. |
| LINQ | [Reporting.cs](../backend/ServiceFlow.Application/Reporting.cs) composes database filters and selects projections, then groups retrieved results for UTC trends and SLA calculations. |
| Async/await | [Operations.cs](../backend/ServiceFlow.Application/Operations.cs) awaits materialization and writes. Sequential awaits keep a single scoped DbContext from being shared across concurrent operations. |
| REST API design | [ApiControllers.cs](../backend/ServiceFlow.Api/ApiControllers.cs) uses resource IDs for details, PUT for replacing editable inputs, and transition subresources for explicit workflow commands. |
| SQL Server relationships | [ServiceFlowDb.cs](../backend/ServiceFlow.Infrastructure/ServiceFlowDb.cs) configures engineer and requester as separate user relationships. The SLA event foreign key spans ticket ID and cycle. |
| Database transactions | [Accounts.cs](../backend/ServiceFlow.Api/Accounts.cs) starts transactions around Identity calls plus audit records. Each change transition adds its decision and notification before one atomic EF save. |
| Authentication and authorization | [Accounts.cs](../backend/ServiceFlow.Api/Accounts.cs) proves credentials and issues a signed JWT. [Operations.cs](../backend/ServiceFlow.Application/Operations.cs) checks visibility and action permissions for the authenticated actor. |
| Background services | [PeopleAndWorker.cs](../backend/ServiceFlow.Infrastructure/PeopleAndWorker.cs) uses a periodic timer and one EF scope per ticket. The SLA event and notification keys enforce deduplication beyond process lifetime. |
| Exception handling | [Program.cs](../backend/ServiceFlow.Api/Program.cs) maps application rule, authorization, missing-record and concurrency exceptions to Problem Details responses. |
| Unit and integration testing | [WorkflowTests.cs](../tests/ServiceFlow.UnitTests/WorkflowTests.cs) tests rules with fixed timestamps. [ApiTests.cs](../tests/ServiceFlow.IntegrationTests/ApiTests.cs) runs HTTP requests through TestServer with the actual SQL Server provider and migration. |
