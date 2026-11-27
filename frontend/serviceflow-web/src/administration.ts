import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, Directive, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { Api, Audit, Notice, Page, Person, Policy, Session, Sla, Ticket, compact, human, managers } from './api';
import { Feedback, Pager, Screen } from './ui';

@Directive()
abstract class PageScreen<T> extends Screen {
  protected readonly api = inject(Api);
  readonly data = signal<Page<T> | null>(null);
  readonly human = human;
  readonly compact = compact;
  protected async fetch(path: string, page: number, query: Record<string, string | boolean> = {}) {
    this.data.set(await this.api.get<Page<T>>(path, { page, ...query }));
  }
}

@Component({
  imports: [RouterLink, DatePipe, DecimalPipe, MatButtonModule, Feedback, Pager],
  template: `
  <header class="page-header"><div><p class="eyebrow">Service levels</p><h1>SLA monitoring</h1>
    <p>Review response and resolution targets on active tickets.</p></div><div class="actions">
    @if (auth.can(...managers)) {<a mat-stroked-button routerLink="/sla/policies">Manage policies</a>}
    <button mat-flat-button (click)="refresh(data()?.pageNumber ?? 1)" [disabled]="loading()">Refresh</button></div></header>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh(1)"/>
  @if (data(); as p) {
    <section class="panel">
      <div class="section-heading"><div><h2>Active SLA targets</h2><p>{{p.total}} active tickets · 24/7 calendar</p></div></div>
      @if (p.items.length) {
        <div class="table-scroll"><table aria-label="Active SLA targets"><thead><tr><th>Ticket</th><th>Priority</th><th>Response target</th><th>Resolution target</th></tr></thead><tbody>
          @for (r of p.items; track r.ticket.id) {
            <tr><td><a class="record-link" [routerLink]="['/tickets', r.ticket.id]">{{r.ticket.subject}}</a><small class="record-id" [title]="r.ticket.number">{{compact(r.ticket.number)}}</small></td><td>{{r.sla.appliedPriority}}</td>
            @for (target of [r.sla.response, r.sla.resolution]; track $index) {
              <td><span class="tag" [attr.data-status]="target.status">{{human(target.status)}}</span><small class="record-id">{{target.deadline | date:'medium'}}</small>
                @if (target.remainingMinutes !== null) {
                  <small class="record-id">{{(target.remainingMinutes < 0 ? -target.remainingMinutes : target.remainingMinutes) | number:'1.0-1'}}
                    min {{target.remainingMinutes < 0 ? 'overdue' : 'remaining'}}</small>
                }</td>
            }</tr>
          }
        </tbody></table></div>
      } @else {<div class="empty">There are no active SLA targets in your queue.</div>}
      <sf-pager [page]="p.pageNumber" [size]="p.pageSize" [total]="p.total" (change)="refresh($event)"/>
    </section>
  }`
})
export class SlaPage extends PageScreen<{ticket: Ticket; sla: Sla}> {
  readonly auth = inject(Session);
  readonly managers = managers;
  constructor() { super(); void this.refresh(1); }
  refresh(page: number) { return this.load(() => this.fetch('sla', page)); }
}

@Component({
  imports: [RouterLink, ReactiveFormsModule, MatButtonModule, Feedback],
  template: `
  <a class="back-link" routerLink="/sla">SLA monitoring</a>
  <header class="page-header"><div><p class="eyebrow">Service levels</p><h1>SLA policy management</h1>
    <p>Set targets for future SLA cycles on the 24/7 calendar.</p></div></header>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh()"/>
  <div class="detail-grid">
    <section class="panel"><h2>Policies by priority</h2>
      <div class="table-scroll"><table aria-label="SLA policies"><thead><tr><th>Priority</th><th>Response</th><th>Resolution</th><th>Warning</th><th></th></tr></thead><tbody>
        @for (p of policies(); track p.priority) {
          <tr><td><span class="tag" [attr.data-status]="p.priority">{{p.priority}}</span></td><td>{{p.responseMinutes}} min</td>
            <td>{{p.resolutionMinutes}} min</td><td>{{p.warningPercent}}%</td><td><button mat-button (click)="edit(p)" [attr.aria-label]="'Edit ' + p.priority">Edit</button></td></tr>
        } @empty {<tr><td colspan="5">No policies are available.</td></tr>}
      </tbody></table></div>
    </section>
    @if (selected(); as p) {
      <section class="panel"><h2>Edit {{p}} policy</h2><form class="stack" [formGroup]="form" (ngSubmit)="submit()">
        <label>Response target (minutes)<input type="number" min="1" max="525600" formControlName="responseMinutes" required></label>
        <label>Resolution target (minutes)<input type="number" min="1" max="525600" formControlName="resolutionMinutes" required></label>
        <label>Warning threshold (%)<input type="number" min="1" max="100" formControlName="warningPercent" required></label>
        <button mat-flat-button type="submit" [disabled]="form.invalid || saving() || form.controls.resolutionMinutes.value < form.controls.responseMinutes.value">Save policy</button>
      </form></section>
    }
  </div>`
})
export class PoliciesPage extends Screen {
  private readonly api = inject(Api);
  readonly policies = signal<Policy[]>([]);
  readonly selected = signal('');
  readonly form = inject(FormBuilder).nonNullable.group({
    responseMinutes: [15, [Validators.required, Validators.min(1), Validators.max(525600)]],
    resolutionMinutes: [240, [Validators.required, Validators.min(1), Validators.max(525600)]],
    warningPercent: [80, [Validators.required, Validators.min(1), Validators.max(100)]]
  });
  constructor() { super(); void this.refresh(); }
  refresh() { return this.load(() => this.fetch()); }
  private async fetch() { this.policies.set(await this.api.get<Policy[]>('sla-policies')); }
  edit(p: Policy) { this.selected.set(p.priority); this.form.patchValue(p); }
  submit() {
    if (this.form.invalid || !this.selected()) return;
    void this.save(async () => {
      await this.api.send('PUT', 'sla-policies/' + this.selected(), this.form.getRawValue());
      await this.fetch(); this.selected.set('');
    }, 'Policy updated', 'Apply this policy to future SLA cycles?');
  }
}

@Component({
  imports: [RouterLink, DatePipe, ReactiveFormsModule, MatButtonModule, Feedback, Pager],
  template: `
  <header class="page-header"><div><p class="eyebrow">Workspace</p><h1>Notifications</h1><p>Assignments, service level alerts, and change updates.</p></div></header>
  <form class="panel filters" [formGroup]="filters" (ngSubmit)="refresh(1)">
    <label class="checkbox"><input type="checkbox" formControlName="unread"> Unread only</label>
    <button mat-flat-button type="submit" [disabled]="loading()">Apply filter</button>
  </form>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh(1)"/>
  @if (data(); as p) {
    <section class="panel"><h2>Inbox</h2>
      <ul class="notice-list">@for (notice of p.items; track notice.id) {
        <li><div><strong>{{notice.message}}</strong><small>{{notice.at | date:'medium'}}</small></div><div class="actions">
          @if (!notice.readAt) {<span class="tag" data-status="Open">Unread</span><button mat-button (click)="markRead(notice.id)" [disabled]="saving()">Mark as read</button>}
          <a mat-button [routerLink]="[notice.entityType === 'Ticket' ? '/tickets' : '/changes', notice.entityId]">Open record</a>
        </div></li>
      } @empty {<li class="empty">No notifications match this filter.</li>}</ul>
      <sf-pager [page]="p.pageNumber" [size]="p.pageSize" [total]="p.total" (change)="refresh($event)"/>
    </section>
  }`
})
export class NotificationsPage extends PageScreen<Notice> {
  readonly filters = inject(FormBuilder).nonNullable.group({ unread: false });
  constructor() { super(); void this.refresh(1); }
  refresh(page: number) { return this.load(() => this.fetch('notifications', page, this.filters.getRawValue())); }
  markRead(id: string) {
    void this.save(async () => {
      await this.api.send('PATCH', 'notifications/' + id + '/read');
      const current = this.data();
      await this.fetch('notifications', current && current.pageNumber > 1 && current.items.length === 1 && this.filters.controls.unread.value
        ? current.pageNumber - 1 : current?.pageNumber ?? 1, this.filters.getRawValue());
    }, 'Marked as read');
  }
}

@Component({
  imports: [DatePipe, ReactiveFormsModule, MatButtonModule, Feedback, Pager],
  template: `
  <header class="page-header"><div><p class="eyebrow">Administration</p><h1>Audit logs</h1><p>Review the application activity trail.</p></div></header>
  <form class="panel filters" [formGroup]="filters" (ngSubmit)="refresh(1)">
    <label>Entity type<select aria-label="Entity type" formControlName="type"><option value="">All entities</option><option value="Ticket">Ticket</option>
      <option value="ChangeRequest">Change request</option><option value="User">User</option><option value="SlaPolicy">SLA policy</option></select></label>
    <button mat-flat-button type="submit" [disabled]="loading()">Apply filter</button>
  </form>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh(1)"/>
  @if (data(); as p) {
    <section class="panel"><h2>Recorded activity</h2>
      @if (p.items.length) {
        <div class="table-scroll"><table aria-label="Audit logs"><thead><tr><th>Timestamp</th><th>Action</th><th>Entity</th><th>Actor ID</th><th>Previous value</th><th>New value</th></tr></thead><tbody>
          @for (a of p.items; track a.id) {
            <tr><td>{{a.at | date:'medium'}}</td><td>{{human(a.action)}}</td><td>{{human(a.entityType)}}<small class="record-id" [title]="a.entityId">{{compact(a.entityId)}}</small></td>
              <td [title]="a.actorId ?? ''">{{a.actorId ? compact(a.actorId) : 'System'}}</td>
              <td [title]="a.previousValue ?? ''">{{compact(a.previousValue ?? '—')}}</td><td [title]="a.newValue ?? ''">{{compact(a.newValue ?? '—')}}</td></tr>
          }
        </tbody></table></div>
      } @else {<div class="empty">No audit records match this filter.</div>}
      <sf-pager [page]="p.pageNumber" [size]="p.pageSize" [total]="p.total" (change)="refresh($event)"/>
    </section>
  }`
})
export class AuditPage extends PageScreen<Audit> {
  readonly filters = inject(FormBuilder).nonNullable.group({ type: '' });
  constructor() { super(); void this.refresh(1); }
  refresh(page: number) { return this.load(() => this.fetch('audit-logs', page, this.filters.getRawValue())); }
}

@Component({
  imports: [ReactiveFormsModule, MatButtonModule, Feedback],
  template: `
  <header class="page-header"><div><p class="eyebrow">Administration</p><h1>User management</h1>
    <p>Create accounts, manage roles, and control account access.</p></div><button mat-flat-button (click)="create()">Add user</button></header>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh()"/>
  <div class="detail-grid">
    <section class="panel"><h2>Users</h2>
      @if (users().length) {
        <div class="table-scroll"><table aria-label="Users"><thead><tr><th>Name</th><th>Role</th><th>Status</th><th></th></tr></thead><tbody>
          @for (u of users(); track u.id) {
            <tr><td>{{u.displayName}}<small class="record-id">{{u.email}}</small></td><td>{{u.roles.join(', ')}}</td>
              <td><span class="tag" [attr.data-status]="u.active ? 'Achieved' : 'Cancelled'">{{u.active ? 'Active' : 'Inactive'}}</span></td>
              <td>@if (u.id !== auth.user()?.id) {<button mat-button (click)="edit(u)" [attr.aria-label]="'Edit ' + u.displayName">Edit</button>}</td></tr>
          }
        </tbody></table></div>
      } @else {<div class="empty">No user accounts are available.</div>}
    </section>
    @if (editing()) {
      <section class="panel"><h2>{{selected() ? 'Edit user' : 'Add user'}}</h2>
        @if (selected(); as person) {<p class="muted">{{person.displayName}} · {{person.email}}</p>}
        <form class="stack" [formGroup]="form" (ngSubmit)="submit()">
          @if (!selected()) {
            <label>Display name<input formControlName="displayName" maxlength="120" required></label>
            <label>Email<input type="email" formControlName="email" autocomplete="off" maxlength="256" required></label>
            <label>Initial password<input type="password" formControlName="password" autocomplete="new-password" minlength="12" maxlength="256" required></label>
            <small class="muted">Use at least 12 characters with upper and lowercase letters, a digit, and a symbol.</small>
          }
          <label>Role<select aria-label="Role" formControlName="role" required>@for (role of roles(); track role) {<option [value]="role">{{role}}</option>}</select></label>
          @if (selected()) {<label class="checkbox"><input type="checkbox" formControlName="active"> Account active</label>}
          <div class="actions"><button mat-flat-button type="submit" [disabled]="saving() || form.invalid">{{selected() ? 'Save changes' : 'Create user'}}</button>
            <button mat-button type="button" (click)="editing.set(false)" [disabled]="saving()">Cancel</button></div>
        </form>
      </section>
    }
  </div>`
})
export class UsersPage extends Screen {
  private readonly api = inject(Api);
  readonly auth = inject(Session);
  readonly users = signal<Person[]>([]);
  readonly roles = signal<string[]>([]);
  readonly editing = signal(false);
  readonly selected = signal<Person | null>(null);
  readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]], displayName: ['', Validators.required],
    password: ['', [Validators.required, Validators.minLength(12)]], role: ['Requester', Validators.required], active: true
  });
  constructor() { super(); void this.refresh(); }
  refresh() { return this.load(() => this.fetch()); }
  private async fetch() {
    const [users, roles] = await Promise.all([this.api.get<Person[]>('users'), this.api.get<string[]>('roles')]);
    this.users.set(users);
    this.roles.set(roles);
  }
  create() {
    this.selected.set(null); this.form.reset();
    for (const control of [this.form.controls.email, this.form.controls.displayName, this.form.controls.password]) control.enable();
    this.editing.set(true);
  }
  edit(person: Person) {
    this.selected.set(person); this.form.reset({ role: person.roles[0] ?? 'Requester', active: person.active });
    for (const control of [this.form.controls.email, this.form.controls.displayName, this.form.controls.password]) control.disable();
    this.editing.set(true);
  }
  submit() {
    if (this.form.invalid) return;
    const values = this.form.getRawValue();
    const person = this.selected();
    void this.save(async () => {
      if (person) await this.api.send('PATCH', 'users/' + person.id, { role: values.role, active: values.active });
      else await this.api.send('POST', 'users', { email: values.email, displayName: values.displayName, password: values.password, role: values.role });
      this.form.reset();
      this.editing.set(false);
      await this.fetch();
    }, person ? 'User updated' : 'User created', person ? 'Confirm this role or account access update?' : undefined);
  }
}
