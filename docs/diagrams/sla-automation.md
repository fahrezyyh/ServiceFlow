# SLA automation

```mermaid
flowchart TD
    A[Ticket created or reopened] --> B[Snapshot priority, response and resolution budgets, warning percent]
    B --> C[Track UTC elapsed time minus pauses]
    D[Worker checks active tickets and workflow events evaluate targets] --> C
    C --> E[Evaluate response and resolution separately]
    E --> F{Warning or breach?}
    F -->|Yes| G{Event exists for this ticket, cycle, target and status?}
    G -->|No| H[Save SLA event, audit row and in-app notifications]
    G -->|Yes| I[Continue monitoring]
    F -->|No| I
    H --> I
    C --> J[Freeze elapsed time and adjusted deadline when each milestone completes]
    J --> K[Preserve history across reopenings and later policy changes]
```

The hosted worker also sends in-app reminders for scheduled changes starting within 24 hours. See the [SLA rules](../BUSINESS_RULES.md).
