import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { Api, Change, ChangeDetail, DirectoryEntry, Option, Page, Session, changeStates, changeTypes, compact, human, managers, operators, severity } from './api';
import { Feedback, Pager, Screen } from './ui';
import { Activity } from './tickets';

@Component({
  imports: [RouterLink, ReactiveFormsModule, MatButtonModule, DatePipe, Feedback, Pager],
  template: `
  <header class="page-header"><div><p class="eyebrow">Change management</p><h1>{{approvals ? 'Approval queue' : 'Change requests'}}</h1>
    <p>{{approvals ? 'Review requests assigned to you for a decision.' : 'Track risk, approval, scheduling, and implementation.'}}</p></div>
    @if (!approvals) {<a mat-flat-button routerLink="/changes/new">Create change</a>}
  </header>
  <form class="panel filters" [formGroup]="filters" (ngSubmit)="refresh(1)" aria-label="Change filters">
    <label class="grow">Search<input formControlName="search" maxlength="180" placeholder="Title or change number"></label>
    @if (!approvals) {<label>Status<select aria-label="Status" formControlName="status"><option value="">All statuses</option>
      @for (s of states; track s) {<option [value]="s">{{human(s)}}</option>}</select></label>}
    <button mat-flat-button type="submit" [disabled]="loading()">Apply filters</button>
  </form>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh(1)"/>
  @if (data(); as p) {
    <section class="panel"><div class="section-heading"><div><h2>{{approvals ? 'Awaiting decision' : 'Change register'}}</h2><p>{{p.total}} matching changes</p></div></div>
    @if (p.items.length) {
      <div class="table-scroll"><table aria-label="Change requests"><thead><tr><th>Change</th><th>Type</th><th>Risk</th><th>Status</th><th>Planned start</th></tr></thead><tbody>
        @for (c of p.items; track c.id) {
          <tr><td><a class="record-link" [routerLink]="['/changes', c.id]">{{c.title}}</a><small class="record-id" [title]="c.number">{{compact(c.number)}}</small></td>
            <td>{{c.type}}</td><td><span class="tag" [attr.data-status]="c.risk">{{c.risk}}</span></td>
            <td><span class="tag" [attr.data-status]="c.status">{{human(c.status)}}</span></td><td>{{c.plannedStart ? (c.plannedStart | date:'medium') : '—'}}</td></tr>
        }
      </tbody></table></div>
    } @else {<div class="empty">{{approvals ? 'There are no changes awaiting your decision.' : 'No changes match the current filters.'}}</div>}
    <sf-pager [page]="p.pageNumber" [size]="p.pageSize" [total]="p.total" (change)="refresh($event)"/>
    </section>
  }`
})
export class ChangeListPage extends Screen {
  private readonly api = inject(Api);
  readonly approvals = !!inject(ActivatedRoute).snapshot.data['approvals'];
  readonly filters = inject(FormBuilder).nonNullable.group({ search: '', status: '' });
  readonly data = signal<Page<Change> | null>(null);
  readonly states = changeStates;
  readonly human = human;
  readonly compact = compact;
  constructor() { super(); void this.refresh(1); }
  refresh(page: number) {
    return this.load(async () => {
      this.data.set(await this.api.get<Page<Change>>('change-requests', { ...this.filters.getRawValue(), approvals: this.approvals, page }));
    });
  }
}

@Component({
  imports: [RouterLink, ReactiveFormsModule, MatButtonModule, Feedback],
  template: `
  <header class="page-header"><div><p class="eyebrow">Change management</p><h1>{{id ? 'Edit change draft' : 'Create change request'}}</h1>
    <p>Document the impact, implementation steps, and rollback plan.</p></div><a mat-button [routerLink]="id ? ['/changes', id] : ['/changes']">Cancel</a></header>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="initialize()"/>
  <section class="panel form-panel"><form [formGroup]="form" (ngSubmit)="submit()" class="stack">
    <label>Title<input formControlName="title" maxlength="180" required></label>
    <label>Description<textarea formControlName="description" rows="4" maxlength="8000" required></textarea></label>
    <div class="form-grid">
      <label>Service<select aria-label="Service" formControlName="serviceId" required><option value="">Select service</option>@for (s of services(); track s.id) {<option [value]="s.id">{{s.name}}</option>}</select></label>
      <label>Change type<select aria-label="Change type" formControlName="type">@for (type of types; track type) {<option [value]="type">{{type}}</option>}</select></label>
      <label>Risk<select aria-label="Risk" formControlName="risk">@for (risk of risks; track risk) {<option [value]="risk">{{risk}}</option>}</select></label>
    </div>
    <div class="form-grid">
      <label>Business impact<textarea formControlName="businessImpact" rows="3" maxlength="4000" required></textarea></label>
      <label>Technical impact<textarea formControlName="technicalImpact" rows="3" maxlength="4000" required></textarea></label>
      <label>Implementation plan<textarea formControlName="implementationPlan" rows="4" maxlength="4000" required></textarea></label>
      <label>Rollback plan<textarea formControlName="rollbackPlan" rows="4" maxlength="4000" required></textarea></label>
    </div>
    <div><button mat-flat-button type="submit" [disabled]="loading() || form.invalid || saving()">Save draft</button></div>
  </form></section>`
})
export class ChangeFormPage extends Screen {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');
  readonly services = signal<Option[]>([]);
  readonly types = changeTypes;
  readonly risks = severity;
  private readonly evidence = [Validators.required, Validators.maxLength(4000)];
  readonly form = inject(FormBuilder).nonNullable.group({
    title: ['', [Validators.required, Validators.maxLength(180)]], description: ['', [Validators.required, Validators.maxLength(8000)]],
    serviceId: ['', Validators.required], type: 'Normal', risk: 'Medium', businessImpact: ['', this.evidence],
    technicalImpact: ['', this.evidence], implementationPlan: ['', this.evidence], rollbackPlan: ['', this.evidence]
  });
  constructor() { super(); void this.initialize(); }
  initialize() {
    return this.load(async () => {
      this.services.set(await this.api.get<Option[]>('services'));
      if (this.id) this.form.patchValue((await this.api.get<ChangeDetail>('change-requests/' + this.id)).change);
    });
  }
  submit() {
    if (this.form.invalid) return;
    void this.save(async () => {
      const c = await this.api.send<Change>(this.id ? 'PUT' : 'POST', this.id ? 'change-requests/' + this.id : 'change-requests', this.form.getRawValue());
      await this.router.navigate(['/changes', c.id]);
    }, 'Draft saved');
  }
}

@Component({
  imports: [RouterLink, DatePipe, ReactiveFormsModule, MatButtonModule, Feedback, Activity],
  template: `
  <a class="back-link" routerLink="/changes">Change requests</a>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh()"/>
  @if (data(); as d) {
    <header class="page-header"><div><p class="eyebrow">{{d.change.number}}</p><h1>{{d.change.title}}</h1><p>{{d.change.type}} change</p></div>
      @if (canEdit(d.change)) {<a mat-stroked-button [routerLink]="['/changes', id, 'edit']">Edit draft</a>}</header>
    <div class="detail-grid">
      <div class="stack">
        <section class="panel"><div class="section-heading"><h2>Overview</h2><span class="tag" [attr.data-status]="d.change.status">{{human(d.change.status)}}</span></div>
          <p class="preserve">{{d.change.description}}</p>
          <dl class="details">
            <div><dt>Affected service</dt><dd>{{serviceName(d.change.serviceId)}}</dd></div>
            <div><dt>Risk</dt><dd>{{d.change.risk}}</dd></div>
            <div><dt>Created</dt><dd>{{d.change.createdAt | date:'medium'}}</dd></div>
            <div><dt>Requester</dt><dd>{{personName(d.change.requesterId)}}</dd></div>
            <div><dt>Approver</dt><dd>{{personName(d.change.approverId)}}</dd></div>
            <div><dt>Engineer</dt><dd>{{personName(d.change.engineerId)}}</dd></div>
            <div><dt>Planned start</dt><dd>{{d.change.plannedStart ? (d.change.plannedStart | date:'medium') : '—'}}</dd></div>
            <div><dt>Planned end</dt><dd>{{d.change.plannedEnd ? (d.change.plannedEnd | date:'medium') : '—'}}</dd></div>
          </dl>
          @for (part of notes(d.change); track part.title) {
            @if (part.value) {<div class="text-section"><h3>{{part.title}}</h3><p class="preserve">{{part.value}}</p></div>}
          }
        </section>
        <sf-activity [activity]="d.activity"/>
      </div>
      <div class="stack">
        @if (canAssess(d.change)) {
          <section class="panel"><h2>Risk assessment</h2><form class="stack" [formGroup]="assessment" (ngSubmit)="assess()">
            <label>Risk<select aria-label="Risk" formControlName="risk">@for (risk of risks; track risk) {<option [value]="risk">{{risk}}</option>}</select></label>
            <label>Business impact<textarea formControlName="businessImpact" rows="3" maxlength="4000" required></textarea></label>
            <label>Technical impact<textarea formControlName="technicalImpact" rows="3" maxlength="4000" required></textarea></label>
            <button mat-stroked-button type="submit" [disabled]="assessment.invalid || saving()">Save assessment</button>
          </form></section>
        }
        @if (transitions(d.change).length) {
          <section class="panel"><h2>Workflow actions</h2><form class="stack" [formGroup]="form" (ngSubmit)="submit()">
            <label>Next status<select aria-label="Next status" formControlName="status" required><option value="">Select status</option>
              @for (s of transitions(d.change); track s) {<option [value]="s">{{human(s)}}</option>}</select></label>
            @if (status === 'UnderReview') {
              <label>Approver<select aria-label="Approver" formControlName="approverId" required><option value="">Select approver</option>
                @for (p of role('Approver'); track p.id) {@if (p.id !== d.change.requesterId) {<option [value]="p.id">{{p.displayName}}</option>}}</select></label>
            }
            @if (status === 'Scheduled') {
              <label>Engineer<select aria-label="Engineer" formControlName="engineerId" required><option value="">Select engineer</option>
                @for (p of role('Support Engineer'); track p.id) {<option [value]="p.id">{{p.displayName}}</option>}</select></label>
              <label>Planned start (local)<input formControlName="plannedStart" type="datetime-local" required></label>
              <label>Planned end (local)<input formControlName="plannedEnd" type="datetime-local" required></label>
            }
            @if (requiresNotes()) {
              <label>{{['Approved','Rejected'].includes(status) ? 'Decision notes' : 'Result notes'}}<textarea formControlName="notes" rows="4" maxlength="4000" required></textarea></label>
            }
            <button mat-flat-button type="submit" [disabled]="form.invalid || saving() || !ready()">Update status</button>
          </form></section>
        }
        <section class="panel"><h2>Approval history</h2><ol class="timeline">
          @for (a of d.approvals; track a.id) {
            <li><strong>{{a.approved ? 'Approved' : 'Rejected'}} · {{personName(a.actorId)}}</strong><time>{{a.at | date:'medium'}}</time><p class="preserve">{{a.notes}}</p></li>
          } @empty {<li class="muted">No approval decisions yet.</li>}
        </ol></section>
      </div>
    </div>
  }`
})
export class ChangePage extends Screen {
  private readonly api = inject(Api);
  private readonly auth = inject(Session);
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id')!;
  readonly path = 'change-requests/' + this.id;
  readonly services = signal<Option[]>([]);
  readonly directory = signal<DirectoryEntry[]>([]);
  readonly data = signal<ChangeDetail | null>(null);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly form = this.fb.group({
    status: ['', Validators.required], notes: [''], approverId: [''], engineerId: [''], plannedStart: [''], plannedEnd: ['']
  });
  readonly assessment = this.fb.group({
    risk: 'Medium', businessImpact: ['', [Validators.required, Validators.maxLength(4000)]],
    technicalImpact: ['', [Validators.required, Validators.maxLength(4000)]]
  });
  readonly risks = severity;
  readonly human = human;
  constructor() { super(); void this.refresh(); }
  refresh() { return this.load(() => this.fetch()); }
  private async fetch() {
    const [detail, services, directory] = await Promise.all([
      this.api.get<ChangeDetail>(this.path), this.api.get<Option[]>('services'),
      this.auth.can(...operators) ? this.api.get<DirectoryEntry[]>('directory') : Promise.resolve([])
    ]);
    this.data.set(detail);
    this.assessment.patchValue(detail.change);
    this.services.set(services);
    this.directory.set(directory);
  }
  get status() { return this.form.controls.status.value; }
  role(role: string) { return this.directory().filter(p => p.roles.includes(role)); }
  personName(id: string | null) {
    if (id === null) return '—';
    if (id === this.auth.user()?.id) return 'You';
    return this.directory().find(p => p.id === id)?.displayName ?? 'Assigned team member';
  }
  serviceName(id: string) { return this.services().find(s => s.id === id)?.name ?? '—'; }
  canEdit(c: Change) { return c.status === 'Draft' && (c.requesterId === this.auth.user()?.id || this.auth.can(...managers)); }
  canAssess(c: Change) { return this.auth.can(...managers) && ['Submitted', 'UnderReview'].includes(c.status); }
  assess() {
    if (this.assessment.invalid) return;
    void this.save(async () => {
      await this.api.send('PUT', this.path + '/assessment', this.assessment.getRawValue());
      await this.fetch();
    }, 'Risk assessment updated');
  }
  notes(c: Change) {
    return [
      { title: 'Business impact', value: c.businessImpact }, { title: 'Technical impact', value: c.technicalImpact },
      { title: 'Implementation plan', value: c.implementationPlan }, { title: 'Rollback plan', value: c.rollbackPlan },
      { title: 'Implementation result', value: c.implementationResult }, { title: 'Rollback result', value: c.rollbackResult },
      { title: 'Failure reason', value: c.failureReason },
      { title: 'Validation result', value: c.validationResult }
    ];
  }
  transitions(c: Change): string[] {
    const id = this.auth.user()?.id;
    const manages = this.auth.can(...managers);
    const executes = manages || (this.auth.can('Support Engineer') && c.engineerId === id);
    const owns = c.requesterId === id;
    switch (c.status) {
      case 'Draft': return owns || manages ? ['Submitted', 'Cancelled'] : [];
      case 'Submitted': return manages ? ['UnderReview', 'Cancelled'] : owns ? ['Cancelled'] : [];
      case 'UnderReview': return [
        ...(this.auth.can('Approver') && c.approverId === id && !owns ? ['Approved', 'Rejected'] : []),
        ...(manages ? ['Cancelled'] : [])
      ];
      case 'Approved': return manages ? ['Scheduled', 'Cancelled'] : [];
      case 'Scheduled': return [...(executes ? ['InProgress'] : []), ...(manages ? ['Cancelled'] : [])];
      case 'InProgress': return executes ? ['Implemented', 'Failed'] : [];
      case 'Implemented': return executes ? ['Validation', 'Failed'] : [];
      case 'Validation': return [...(manages ? ['Closed'] : []), ...(executes ? ['Failed'] : [])];
      case 'Failed': return executes ? ['RolledBack'] : [];
      case 'RolledBack': return manages ? ['Closed'] : [];
      default: return [];
    }
  }
  requiresNotes() { return ['Approved', 'Rejected', 'Implemented', 'Failed', 'RolledBack', 'Validation'].includes(this.status); }
  ready() {
    const f = this.form.getRawValue();
    if (f.status === 'UnderReview') return !!f.approverId;
    if (f.status === 'Scheduled') return !!f.engineerId && !!f.plannedStart && !!f.plannedEnd && f.plannedEnd > f.plannedStart;
    return !this.requiresNotes() || !!f.notes.trim();
  }
  submit() {
    if (this.form.invalid || !this.ready()) return;
    const f = this.form.getRawValue();
    const body = {
      ...f, plannedStart: f.status === 'Scheduled' ? new Date(f.plannedStart).toISOString() : null,
      plannedEnd: f.status === 'Scheduled' ? new Date(f.plannedEnd).toISOString() : null
    };
    void this.save(async () => {
      await this.api.send('POST', this.path + '/transitions', body);
      this.form.reset();
      await this.fetch();
    }, 'Change status updated', ['Approved', 'Rejected', 'Closed', 'Cancelled', 'RolledBack'].includes(this.status) ? 'Confirm this change decision?' : undefined);
  }
}
