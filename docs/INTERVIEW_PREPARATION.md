# Interview preparation

**Why a modular monolith?** Ticket, change, SLA and Identity operations share one consistency boundary. Separate projects make dependencies explicit and one API process keeps deployment and debugging practical.

**How do concurrent requests get unique numbers?** Ticket and change numbers carry the full public GUID suffix and SQL Server enforces uniqueness. Ticket, SLA, change and policy mutations use SQL row versions. The API maps an optimistic conflict to HTTP 409.

**How do you make SLA history stable?** A ticket captures target values and warning percentage per cycle. Each milestone freezes its elapsed duration and its adjusted deadline. Reopening starts a new cycle and retains the preceding measurements.

**What if the worker restarts?** It recalculates from UTC values persisted in SQL Server. Its composite event key and the unique inbox key bound notifications to one milestone per target and cycle.

**How do you prevent self-approval?** The transition checks the authenticated approver's role, designated approver ID, and requester ID on the server. The decision, state, audit, and notification commit together.

**Explain logout and deactivation.** A JWT identifies a durable session. Logout stamps that session revoked. Administrative account changes refresh the Identity security stamp. Future authenticated requests verify both the token and persisted session state.

**How do you prove SQL isolation in tests?** The fixture generates a new `ServiceFlow_Test_` database name, applies the migration, and verifies the name before dropping it. The development database stays available between runs.

**What would you change before supporting larger deployments?** Move suitable dashboard summaries into grouped SQL, page the monitor's scan, add session and event retention, externalize the identity provider, and exercise point-in-time database recovery.

**Why can the dashboard show 100% completed within SLA alongside breaches?** The percentage counts completed resolution cycles where both targets were met. The breach count also includes active cycles. The release copy names the completed cohort so an overdue active incident is easy to interpret.
