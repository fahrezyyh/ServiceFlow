# ServiceFlow portfolio case study

ServiceFlow is an independent, AI-assisted Backend Engineering portfolio project by Fahrezy H. It uses a synthetic IT service desk to explore how a backend enforces workflow rules, tracks deadlines, and makes operational decisions auditable.

## Design problem

A ticket can be assigned, paused, resolved, or reopened. Those actions affect what the requester sees, who can act next, and whether an SLA has been met. Change requests add separate decision-makers and evidence requirements. ServiceFlow records these transitions and associated notifications in SQL Server so the result can be inspected afterward.

## Engineering decisions

- A .NET modular monolith shares a consistency boundary while separating HTTP, application orchestration, domain rules, and EF Core persistence.
- Object-scoped queries and server-side transition checks combine role and ownership. The designated approver must be someone other than the requester.
- SLA cycles preserve the policy applied when the cycle starts. A hosted worker evaluates active targets and unique keys make repeated alerts safe.
- The application commits workflow state, history, audit, and in-app notifications together. SQL row versions detect conflicting updates.
- Identity handles password hashing. JWTs carry short-lived session identifiers and each authenticated request checks the persisted session, active flag, and security stamp.

## Evidence and trade-offs

The test suite covers domain rules, SQL persistence, and cross-role workflows. Chromium captures show a synthetic VPN outage, completed service request, active SLA breaches, and changes awaiting approval or scheduled. See the [test report](../TEST_REPORT.md), [screenshots](../screenshots/README.md), and [diagrams](../diagrams/README.md).

The Docker profile is designed for a local review. The current SLA calendar runs 24/7, analytics aggregate scoped data in-process, and alert delivery stays within the application's inbox. Production operation would require deployment-specific security configuration and operational controls. See the [security review](../SECURITY_NOTES.md).
