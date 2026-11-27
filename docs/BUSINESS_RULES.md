# Business rules

## Ticket lifecycle

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> Assigned
    Open --> Cancelled
    Assigned --> InProgress
    Assigned --> Cancelled
    InProgress --> Pending
    InProgress --> Resolved
    InProgress --> Cancelled
    Pending --> InProgress
    Pending --> Cancelled
    Resolved --> Closed
    Resolved --> InProgress: reopen
```

Open tickets can be edited by their requester or a manager or administrator. A manager or administrator assigns an active Support Engineer and a support group. Management and the assigned engineer can work on active tickets. The requester can comment on visible tickets, cancel their own open ticket, close their own resolved ticket, or reopen it. Resolved requires resolution notes. Closed and Cancelled are terminal. Engineers see their own requests and assigned tickets. Administrators and Service Managers see all tickets. Other roles see their own requests.

Low, Medium, and High score 0, 1, and 2. Sum 4 is P1, 3 is P2, 1 or 2 is P3, and 0 is P4. A support engineer assigned to the ticket or management can override the displayed priority before it resolves. Priority and policy edits affect future cycles. Reopening a resolved ticket creates a new response and resolution cycle using the policy for the current priority, while completed cycles keep their captured dates and elapsed durations.

## SLA calendar and formulas

The calendar is continuous **24/7**, including weekends and holidays. The values below are synthetic portfolio targets.

| Priority | Response | Resolution | Warning threshold |
|---|---:|---:|---:|
| P1 Critical | 15 min | 240 min | 80% |
| P2 High | 30 min | 480 min | 80% |
| P3 Medium | 60 min | 1440 min | 80% |
| P4 Low | 120 min | 2880 min | 80% |

- Cycle start is ticket creation or reopen time. Application time comes from `TimeProvider.GetUtcNow()`.
- Pause duration is the accumulated duration of completed Pending intervals plus the current Pending interval if one is open. Moving to In Progress resumes and exiting Pending for cancellation freezes the cycle.
- Active elapsed = evaluation time − cycle start − pause duration. Cancellation substitutes the cancellation timestamp for evaluation time.
- Deadline = cycle start + target minutes + pause duration. The deadline and net elapsed are frozen independently when each target completes.
- Remaining = target minutes − active elapsed. The API returns a negative value when overdue, and the UI displays its magnitude as minutes overdue. Completed and cancelled targets hide remaining time.
- First response is the first staff comment by someone other than the requester, or the first work start or resolution transition in that cycle. A reopen starts a fresh cycle and the next qualifying action records response.
- A completed target is Achieved when elapsed ≤ target, and Breached when elapsed > target. An unfinished target is Breached when elapsed > target, otherwise Paused during a pause, otherwise Warning when elapsed ≥ target × warning percentage, otherwise Within SLA. Exact equality is still on time for completion.
- The worker checks active cycles every 60 seconds by default. It emits at most one warning and one breach per target and cycle. If the first observation occurs after the deadline, the worker records the breach directly. Resolved, closed, and cancelled tickets leave active monitoring. Alerts go to the assigned engineer or requester and active Service Managers.

```mermaid
flowchart TD
    Tick["Worker tick or qualifying transition"] --> Active["Load current SLA cycle"]
    Active --> Compute["Compute net elapsed and target states"]
    Compute --> Event{"New warning or breach?"}
    Event -->|Yes| Save["Persist event, recipient notifications, and audit"]
    Event -->|No| End["No escalation write"]
    Save --> End
```

## Change lifecycle

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Submitted
    Submitted --> UnderReview
    UnderReview --> Approved
    UnderReview --> Rejected
    Approved --> Scheduled
    Scheduled --> InProgress
    InProgress --> Implemented
    Implemented --> Validation
    Validation --> Closed
    InProgress --> Failed
    Implemented --> Failed
    Validation --> Failed
    Failed --> RolledBack
    RolledBack --> Closed
    Draft --> Cancelled
    Submitted --> Cancelled
    UnderReview --> Cancelled
    Approved --> Cancelled
    Scheduled --> Cancelled
```

The requester or management can submit a draft. Management can revise the risk and impact during submission or review. Management designates an active Approver independent of the requester. Only that account can approve or reject and must give notes. Standard, Normal, and Emergency all use this approval gate. Management schedules a future, ordered interval and assigns an active engineer. The engineer or management records implementation, failure, rollback, and validation evidence. Management closes validated or rolled back changes. Requesters can cancel their own Draft or Submitted changes. Management can cancel a preimplementation change. Planned times track the scheduled window. Starting work remains an explicit authorized action.

## Dashboard calculations

Filters apply to records visible to the caller. Creation dates use an inclusive UTC start and exclusive UTC end. The UI includes the selected through-date by sending the following midnight. Priority and category filter tickets. The engineer and dates filter tickets and changes.

| Metric | Calculation |
|---|---|
| Total, Open, In Progress, Resolved, Closed | Count matching tickets and current status buckets. |
| Critical incidents | Matching incidents with current priority P1. |
| Completed within SLA | Completed resolution cycles with both targets achieved divided by completed resolution cycles, multiplied by 100. Empty denominator returns null. |
| SLA breaches | Matching cycles with at least one breached target, including active breached cycles. |
| Average response and resolution | Mean net elapsed minutes among completed targets for each measure. |
| SLA performance | Count each response and resolution target by evaluated status. |
| Ticket trend and distributions | Ticket creations grouped by UTC day, and current ticket and change status counts. |
| Pending changes | Submitted and Under Review. |
| Approved changes | Current status Approved. |
| Upcoming changes | Current status Scheduled with a planned start in the next seven days. |
| Engineer workload | Count matching Assigned, In Progress, and Pending tickets grouped by engineer. |

In-app reminders go to the change requester and engineer when a scheduled change enters the 24-hour reminder window. A schedule event and upcoming reminder have separate keys.
