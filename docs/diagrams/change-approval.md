# Change approval workflow

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Submitted
    Submitted --> UnderReview: Management designates an eligible approver
    UnderReview --> Approved: Designated approver records decision and notes
    UnderReview --> Rejected: Designated approver records decision and notes
    Approved --> Scheduled: Management sets engineer and UTC window
    Scheduled --> InProgress: Begin implementation
    InProgress --> Implemented: Record implementation evidence
    Implemented --> Validation
    Validation --> Closed: Record validation evidence
    InProgress --> Failed
    Implemented --> Failed
    Validation --> Failed
    Failed --> RolledBack: Record rollback result
    RolledBack --> Closed: Close after rollback
    Draft --> Cancelled
    Submitted --> Cancelled
    UnderReview --> Cancelled
    Approved --> Cancelled
    Scheduled --> Cancelled
    Rejected --> [*]
    Cancelled --> [*]
    Closed --> [*]
```

The server forbids self-approval and records the approval decision with the transition. Role gates and required evidence are documented in the [business rules](../BUSINESS_RULES.md).
