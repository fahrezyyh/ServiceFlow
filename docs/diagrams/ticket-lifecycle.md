# Ticket lifecycle

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> Assigned: Engineer assigned
    Assigned --> InProgress: Begin work
    InProgress --> Pending: Pause SLA clock
    Pending --> InProgress: Resume SLA clock
    InProgress --> Resolved: Resolution notes
    Resolved --> InProgress: Reopen and start a new SLA cycle
    Resolved --> Closed: Close
    Open --> Cancelled
    Assigned --> Cancelled
    InProgress --> Cancelled
    Pending --> Cancelled
    Closed --> [*]
    Cancelled --> [*]
```

Application authorization gates assignment and transitions. Status history and audit writes accompany transitions. See the [business rules](../BUSINESS_RULES.md).
