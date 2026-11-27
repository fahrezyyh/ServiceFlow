# API reference

The Development Swagger UI serves the live reference at [localhost:5080/swagger](http://localhost:5080/swagger/index.html). The v1 release specification exposes 31 distinct paths and 37 HTTP operations.

Base path is `/api/v1`. Authenticated requests send `Authorization: Bearer <token>`. JSON enums use names such as `InProgress` and `P1`. Date inputs accept ISO 8601 offsets. API times are stored in UTC. Collection responses with pagination include `items`, `total`, `pageNumber`, and `pageSize`. Page and size default to 1 and 20. The size limit is 100.

Swagger UI in Development provides request and response schemas and a Bearer authorization control. [Open Swagger UI](http://localhost:5080/swagger/index.html)

| Method and path | Scope and behavior |
|---|---|
| GET /health | Anonymous process liveness. |
| GET /health/ready | Anonymous SQL connectivity. Responds 503 if SQL is unavailable. |
| POST /auth/login | Anonymous. Accepts email and password. Returns token, expiry, and profile. |
| POST /auth/logout | Revokes the current bearer session. Returns 204. |
| GET /auth/me | Current user profile. |
| GET, POST /users | Administrator only. List or register an account. |
| GET, PATCH /users/{id} | Administrator only. Read a profile or update role and active status. |
| GET /roles, /services, /support-groups, /ticket-categories | Authenticated catalog and role lookup. |
| GET /directory | Operations only. Active IDs, names, and roles for assignment and reporting. |
| GET, POST /tickets | Scoped list or create. List accepts search, type, priority, status, categoryId, engineerId, sort, page, and size. Sort supports oldest and priority. |
| GET, PUT /tickets/{id} | Detail or eligible open-ticket edit. Includes comments, SLA snapshot, and activity for GET. |
| PUT /tickets/{id}/assignment | Management only. Requires an active engineer and a support group. |
| PUT /tickets/{id}/priority | Assigned engineer or management. |
| POST /tickets/{id}/transitions | Apply role and workflow rules. Resolution requires notes. Pending pauses and InProgress resumes the SLA. |
| POST /tickets/{id}/comments | Add a comment to a visible, eligible ticket. |
| GET /tickets/{id}/sla | SLA cycles and evaluated target values for a visible ticket. |
| GET /sla | Scoped active SLA monitoring for Operations. Supports page and size. |
| GET /sla-policies | Operations policy lookup. |
| PUT /sla-policies/{priority} | Management only. Changes response, resolution, and warning budgets for future cycles. |
| GET, POST /change-requests | Scoped list or create a draft. List accepts search, status, approvals, page, and size. |
| GET, PUT /change-requests/{id} | Detail or eligible draft edit. |
| PUT /change-requests/{id}/assessment | Management only. Update the risk and impact of a Submitted or Under Review change. |
| POST /change-requests/{id}/transitions | Apply transition and role rules. Review designates an approver, scheduling requires an engineer and a window, and decisions and implementation outcomes require notes. |
| GET /dashboard, /reports | Visible metrics. Accepts from, to, priority, categoryId, and engineerId. |
| GET /audit-logs | Management only. Supports entity type, page, and size. |
| GET /notifications | Recipient's inbox. Supports unread, page, and size. |
| PATCH /notifications/{id}/read | Recipient marks notification read. Returns 204. |

Creation of tickets, changes, users, and comments returns HTTP 201. Problem Details and validation problem bodies describe HTTP 400, 401, 403, 404, 409, 429, and 500 errors. Inaccessible ownership-scoped records return 404. A conflicting concurrent write returns 409 and prompts the caller to reload.
