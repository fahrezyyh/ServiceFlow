import { HttpClient, HttpErrorResponse, HttpInterceptorFn, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, tap } from 'rxjs';

export interface Person { id: string; email: string; displayName: string; active: boolean; roles: string[] }
export interface DirectoryEntry { id: string; displayName: string; roles: string[] }
export interface Option { id: string; name: string }
export interface Page<T> { items: T[]; total: number; pageNumber: number; pageSize: number }
export interface Login { accessToken: string; expiresAt: string; user: Person }
export interface Ticket {
  id: string; number: string; subject: string; description: string; type: string; categoryId: string;
  requesterId: string; engineerId: string | null; supportGroupId: string | null; priority: string; impact: string;
  urgency: string; status: string; createdAt: string; firstResponseAt: string | null; resolvedAt: string | null;
  closedAt: string | null; resolutionNotes: string | null;
}
export interface Change {
  id: string; number: string; title: string; description: string; requesterId: string; serviceId: string;
  type: string; risk: string; businessImpact: string; technicalImpact: string; implementationPlan: string; rollbackPlan: string;
  engineerId: string | null; approverId: string | null; status: string; createdAt: string;
  plannedStart: string | null; plannedEnd: string | null; implementationResult: string | null;
  failureReason: string | null; rollbackResult: string | null; validationResult: string | null;
}
export interface Target { deadline: string; actualMinutes: number | null; remainingMinutes: number | null; status: string }
export interface Sla { cycle: number; appliedPriority: string; startedAt: string; response: Target; resolution: Target }
export interface Policy { priority: string; responseMinutes: number; resolutionMinutes: number; warningPercent: number }
export interface Audit { id: string; actorId: string | null; action: string; entityType: string; entityId: string;
  previousValue: string | null; newValue: string | null; at: string; description: string }
export interface Comment { id: string; actorId: string; text: string; at: string }
export interface Approval { id: string; actorId: string; approved: boolean; notes: string; at: string }
export interface TicketDetail { ticket: Ticket; sla: Sla; comments: Comment[]; activity: Audit[] }
export interface ChangeDetail { change: Change; approvals: Approval[]; activity: Audit[] }
export interface Notice { id: string; message: string; entityType: string; entityId: string; at: string; readAt: string | null }
export interface Dashboard {
  totalTickets: number; openTickets: number; inProgressTickets: number; resolvedTickets: number; closedTickets: number;
  criticalIncidents: number; slaAchievementPercent: number | null; slaBreaches: number; averageResponseMinutes: number | null;
  averageResolutionMinutes: number | null; pendingChanges: number; approvedChanges: number; upcomingChanges: number;
  ticketStatuses: Record<string, number>; changeStatuses: Record<string, number>; slaPerformance: Record<string, number>;
  ticketTrend: { date: string; count: number }[]; engineerWorkload: { engineerId: string; count: number }[];
}

type Query = Record<string, string | number | boolean | undefined | null>;

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  get<T>(path: string, query: Query = {}) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== '' && value !== undefined && value !== null) params = params.set(key, value);
    }
    return firstValueFrom(this.http.get<T>('/api/v1/' + path, { params }));
  }
  send<T>(method: 'POST' | 'PUT' | 'PATCH', path: string, body: unknown = null) {
    return firstValueFrom(this.http.request<T>(method, '/api/v1/' + path, { body }));
  }
}

@Injectable({ providedIn: 'root' })
export class Session {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly value = signal<Login | null>(null);
  private timer?: ReturnType<typeof setTimeout>;
  readonly user = () => this.value()?.user ?? null;
  readonly token = () => this.value()?.accessToken;
  readonly can = (...roles: string[]) => this.user()?.roles.some(role => roles.includes(role)) ?? false;

  async login(email: string, password: string) {
    const result = await this.api.send<Login>('POST', 'auth/login', { email, password });
    this.value.set(result);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.expire(), Math.max(0, Date.parse(result.expiresAt) - Date.now()));
  }

  async logout() {
    await this.api.send<void>('POST', 'auth/logout');
    this.expire();
  }

  expire() {
    this.value.set(null);
    clearTimeout(this.timer);
    void this.router.navigateByUrl('/login');
  }
}

export const bearer: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/v1/') || request.url === '/api/v1/auth/login') return next(request);
  const session = inject(Session);
  const token = session.token();
  return next(token ? request.clone({ setHeaders: { Authorization: 'Bearer ' + token } }) : request).pipe(
    tap({ error: error => { if (error.status === 401 && session.token() === token) session.expire(); } })
  );
};

export function errorMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error;
    const validation = body?.errors ? Object.values(body.errors as Record<string, string[]>).flat()[0] : '';
    return validation || body?.detail || body?.title || (error.status === 0 ? 'Could not reach the ServiceFlow API.' : 'The request could not be completed.');
  }
  return 'The request could not be completed.';
}

export const managers = ['Administrator', 'Service Manager'];
export const operators = [...managers, 'Support Engineer'];
export const priorities = ['P1', 'P2', 'P3', 'P4'];
export const severity = ['Low', 'Medium', 'High'];
export const ticketTypes = ['Incident', 'ServiceRequest', 'Problem', 'InformationRequest'];
export const ticketStates = ['Open', 'Assigned', 'InProgress', 'Pending', 'Resolved', 'Closed', 'Cancelled'];
export const changeTypes = ['Standard', 'Normal', 'Emergency'];
export const changeStates = ['Draft', 'Submitted', 'UnderReview', 'Approved', 'Rejected', 'Scheduled', 'InProgress',
  'Implemented', 'Validation', 'Closed', 'Failed', 'RolledBack', 'Cancelled'];
export const human = (value: string) => value.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/^Sla/, 'SLA').replace(/Sla$/, 'SLA');
export const compact = (value: string) => value.length > 18 ? value.substring(0, 13) + '…' : value;
