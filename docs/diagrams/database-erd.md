# Database ERD

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : holds
    AspNetRoles ||--o{ AspNetUserRoles : grants
    AspNetUsers ||--o{ LoginSessions : owns
    AspNetUsers ||--o{ Tickets : requests
    AspNetUsers o|--o{ Tickets : assigned_to
    TicketCategories ||--o{ Tickets : classifies
    SupportGroups o|--o{ Tickets : supports
    Tickets ||--o{ TicketComments : contains
    Tickets ||--o{ TicketStatusHistories : records
    AspNetUsers ||--o{ TicketComments : writes
    AspNetUsers ||--o{ TicketStatusHistories : acts
    Tickets ||--o{ TicketSlaRecords : tracks_cycles
    TicketSlaRecords ||--o{ SlaEvents : records
    SlaPolicies ||..o{ TicketSlaRecords : supplies_values
    Services ||--o{ ChangeRequests : affects
    AspNetUsers ||--o{ ChangeRequests : requests
    AspNetUsers o|--o{ ChangeRequests : designated_approver
    AspNetUsers o|--o{ ChangeRequests : implements
    ChangeRequests ||--o| ChangeApprovals : has_decision
    ChangeRequests ||--o{ ChangeStatusHistories : records
    AspNetUsers ||--o{ ChangeApprovals : decides
    AspNetUsers ||--o{ ChangeStatusHistories : acts
    AspNetUsers ||--o{ Notifications : receives
    AspNetUsers o|--o{ AuditLogs : acts
    TicketSlaRecords {
        guid TicketId PK, FK
        int Cycle PK
        int AppliedPriority
        int ResponseMinutes
        int ResolutionMinutes
        int WarningPercent
    }
    SlaEvents {
        guid TicketId PK, FK
        int Cycle PK, FK
        string Target PK
        int Status PK
    }
```

The policy connector displays copied values. The application creates the first cycle with the ticket. Identity's ancillary claims, external login, and token tables are omitted here. See the [database design](../DATABASE_DESIGN.md) for indexes and storage conventions.
