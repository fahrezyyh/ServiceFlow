# Database design

The [portfolio ERD](diagrams/database-erd.md) includes the SLA composite keys and workflow actor relationships.

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : has
    AspNetRoles ||--o{ AspNetUserRoles : grants
    AspNetUsers ||--o{ LoginSessions : owns
    AspNetUsers ||--o{ Tickets : requests
    AspNetUsers o|--o{ Tickets : assigned
    SupportGroups o|--o{ Tickets : supports
    TicketCategories ||--o{ Tickets : classifies
    Tickets ||--o{ TicketComments : contains
    Tickets ||--o{ TicketStatusHistories : records
    Tickets ||--|{ TicketSlaRecords : snapshots
    TicketSlaRecords ||--o{ SlaEvents : records
    SlaPolicies ||..o{ TicketSlaRecords : supplies_snapshot_values
    Services ||--o{ ChangeRequests : affects
    AspNetUsers ||--o{ ChangeRequests : requests
    AspNetUsers o|--o{ ChangeRequests : reviews
    AspNetUsers o|--o{ ChangeRequests : implements
    ChangeRequests ||--o| ChangeApprovals : has_decision
    ChangeRequests ||--o{ ChangeStatusHistories : records
    AspNetUsers ||--o{ ChangeApprovals : decides
    AspNetUsers ||--o{ Notifications : receives
    AspNetUsers o|--o{ AuditLogs : acts
```

The dotted policy relationship represents copied values without a foreign key. Audit and notification entity references are type-and-ID pairs so a single table can represent different entity classes. Actor and recipient IDs use Identity foreign keys.

| Table or group | Constraints and access patterns |
|---|---|
| Tickets and ChangeRequests | GUID primary keys, unique full GUID-derived public numbers, required requester and catalog references, optional assignees, and SQL row versions. Indexed by operational status and creation or scheduled time. |
| TicketSlaRecords | Composite key `(TicketId, Cycle)`, row version, frozen budgets and warning threshold, accumulated pause ticks and completion timestamps. |
| SlaEvents | Composite key `(TicketId, Cycle, Target, Status)` enforces one warning and breach per target and cycle. |
| ChangeApprovals | Unique change ID, linked approver, timestamp, decision, and required notes. |
| Notifications | Unique recipient and event key, recipient and timestamp index, nullable read timestamp. |
| AuditLogs | Entity and timestamp indexes, nullable system actor, previous and new workflow values. |
| Identity | Standard ASP.NET Core Identity users, roles, claims, and normalized username. Application email is also the username. Revocable JWT sessions live in `LoginSessions`. |

[ServiceFlowDb.cs](../backend/ServiceFlow.Infrastructure/ServiceFlowDb.cs) defines lengths, foreign keys, index ordering, and seed values. [Migrations](../backend/ServiceFlow.Infrastructure/Migrations) include the generated schema and EF model snapshot. SQL Server's normal relational transaction guarantees apply to the state, audit, and notification writes in a single SaveChanges call.
