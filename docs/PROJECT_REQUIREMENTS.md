# Project requirements

ServiceFlow is an ITIL-aligned teaching implementation for a small IT service desk. It uses synthetic demonstration data and is an independent portfolio project by Fahrezy H.

| Capability | Acceptance evidence |
|---|---|
| Identity | Administrator provisions accounts and assigns roles. Protected resources check both role and ownership. Logout and role or active-status changes revoke access. |
| Tickets | Request intake, engineering assignment, search and sorting, comments, resolution evidence, closure, and eligible reopening have persistent histories. |
| Service levels | Snapshotted response and resolution targets use UTC and a 24/7 calendar. Pending pauses the cycle. A timer detects and persists escalation events. |
| Change management | Draft, submission, review, independent approval, schedule, implementation, validation, closure, and exception branches have persistent decisions and activity. |
| Operations | Filterable reports query actual tickets, change requests, and SLA cycle records. Inbox state and audit activity persist in SQL Server. |
| Verification | The health endpoints respond, migrations run against SQL Server, the Angular app compiles, and the test report records executed checks. |
| Deployment | Local secret generation, persistent SQL volume, local Docker app profile, and GitHub Actions support repeatable verification. |

The release uses in-app notifications and a continuous calendar. Email or chat delivery, CMDB, service catalog fulfillment automation, business hours, multi-tenancy, and external identity are future integrations.
