import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { Api, Audit, DirectoryEntry, Option, Page, Session, Sla, Ticket, TicketDetail, compact, human,
  managers, operators, priorities, severity, ticketStates, ticketTypes } from './api';
import { Feedback, Pager, Screen } from './ui';

@Component({
  imports: [DatePipe, RouterLink, ReactiveFormsModule, MatButtonModule, Feedback, Pager],
  template: `
  <header class="page-header"><div><p class="eyebrow">Ticket management</p><h1>{{title}}</h1>
    <p>Search and track work across the service desk.</p></div><a mat-flat-button routerLink="/tickets/new" [queryParams]="{type: fixedType}">Create ticket</a></header>
  <form [formGroup]="filters" (ngSubmit)="refresh(1)" class="panel filters" aria-label="Ticket filters">
    <label class="grow">Search<input formControlName="search" maxlength="180" placeholder="Subject or ticket number"></label>
    @if (!fixedType) { <label>Type<select aria-label="Type" formControlName="type"><option value="">All types</option>@for (type of types; track type) {<option [value]="type">{{human(type)}}</option>}</select></label> }
    <label>Priority<select aria-label="Priority" formControlName="priority"><option value="">All priorities</option>@for (p of priorities; track p) {<option [value]="p">{{p}}</option>}</select></label>
    <label>Status<select aria-label="Status" formControlName="status"><option value="">All statuses</option>@for (s of states; track s) {<option [value]="s">{{human(s)}}</option>}</select></label>
    <label>Category<select aria-label="Category" formControlName="categoryId"><option value="">All categories</option>@for (c of categories(); track c.id) {<option [value]="c.id">{{c.name}}</option>}</select></label>
    @if (engineers().length) { <label>Engineer<select aria-label="Engineer" formControlName="engineerId"><option value="">All engineers</option>@for (e of engineers(); track e.id) {<option [value]="e.id">{{e.displayName}}</option>}</select></label> }
    <label>Sort by<select aria-label="Sort by" formControlName="sort"><option value="">Newest first</option><option value="oldest">Oldest first</option><option value="priority">Priority</option></select></label>
    <button mat-flat-button type="submit" [disabled]="loading()">Apply filters</button>
  </form>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="initialize()"/>
  @if (data(); as p) {
    <section class="panel">
      <div class="section-heading"><div><h2>{{title}}</h2><p>{{p.total}} matching tickets</p></div></div>
      @if (p.items.length) {
        <div class="table-scroll"><table aria-label="Tickets"><thead><tr><th>Ticket</th><th>Type</th><th>Priority</th><th>Status</th><th>Created</th></tr></thead><tbody>
          @for (ticket of p.items; track ticket.id) {
            <tr><td><a class="record-link" [routerLink]="['/tickets', ticket.id]">{{ticket.subject}}</a><small class="record-id" [title]="ticket.number">{{compact(ticket.number)}}</small></td>
              <td>{{human(ticket.type)}}</td><td><span class="tag" [attr.data-status]="ticket.priority">{{ticket.priority}}</span></td>
              <td><span class="tag" [attr.data-status]="ticket.status">{{human(ticket.status)}}</span></td><td>{{ticket.createdAt | date:'mediumDate'}}</td></tr>
          }
        </tbody></table></div>
      } @else { <div class="empty">No tickets match the current filters.</div> }
      <sf-pager [page]="p.pageNumber" [total]="p.total" [size]="p.pageSize" (change)="refresh($event)"/>
    </section>
  }`
})
export class TicketListPage extends Screen {
  private readonly api = inject(Api);
  private readonly auth = inject(Session);
  readonly fixedType = inject(ActivatedRoute).snapshot.data['type'] as string | undefined;
  readonly title = this.fixedType === 'Incident' ? 'Incidents' : this.fixedType ? 'Service requests' : 'All tickets';
  readonly data = signal<Page<Ticket> | null>(null);
  readonly categories = signal<Option[]>([]);
  readonly engineers = signal<DirectoryEntry[]>([]);
  readonly filters = inject(FormBuilder).nonNullable.group({ search: '', type: '', priority: '', status: '', categoryId: '', engineerId: '', sort: '' });
  readonly types = ticketTypes;
  readonly priorities = priorities;
  readonly states = ticketStates;
  readonly human = human;
  readonly compact = compact;

  constructor() { super(); void this.initialize(); }
  initialize() {
    return this.load(async () => {
      const [categories, directory] = await Promise.all([this.api.get<Option[]>('ticket-categories'),
        this.auth.can(...operators) ? this.api.get<DirectoryEntry[]>('directory') : Promise.resolve([])]);
      this.categories.set(categories);
      this.engineers.set(directory.filter(u => u.roles.includes('Support Engineer')));
      await this.fetch(1);
    });
  }
  refresh(page: number) { return this.load(() => this.fetch(page)); }
  private async fetch(page: number) {
    const query = this.filters.getRawValue();
    this.data.set(await this.api.get<Page<Ticket>>('tickets', { ...query, type: this.fixedType ?? query.type, page }));
  }
}

@Component({
  imports: [RouterLink, ReactiveFormsModule, MatButtonModule, Feedback],
  template: `
  <header class="page-header"><div><p class="eyebrow">Ticket management</p><h1>{{id ? 'Edit ticket' : 'Create ticket'}}</h1>
    <p>Describe the request and its impact on service.</p></div><a mat-button [routerLink]="id ? ['/tickets', id] : ['/tickets']">Cancel</a></header>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="initialize()"/>
  <section class="panel form-panel">
    <form [formGroup]="form" (ngSubmit)="submit()" class="stack">
      <label>Subject<input formControlName="subject" maxlength="180" required></label>
      <label>Description<textarea formControlName="description" rows="6" maxlength="8000" required></textarea></label>
      <div class="form-grid">
        <label>Type<select aria-label="Type" formControlName="type">@for (type of types; track type) {<option [value]="type">{{human(type)}}</option>}</select></label>
        <label>Category<select aria-label="Category" formControlName="categoryId" required><option value="">Select category</option>@for (c of categories(); track c.id) {<option [value]="c.id">{{c.name}}</option>}</select></label>
        <label>Impact<select aria-label="Impact" formControlName="impact">@for (s of severity; track s) {<option [value]="s">{{s}}</option>}</select></label>
        <label>Urgency<select aria-label="Urgency" formControlName="urgency">@for (s of severity; track s) {<option [value]="s">{{s}}</option>}</select></label>
      </div>
      <div><button mat-flat-button type="submit" [disabled]="loading() || saving() || form.invalid">{{id ? 'Save changes' : 'Create ticket'}}</button></div>
    </form>
  </section>`
})
export class TicketFormPage extends Screen {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly id = this.route.snapshot.paramMap.get('id');
  readonly categories = signal<Option[]>([]);
  readonly types = ticketTypes;
  readonly severity = severity;
  readonly human = human;
  readonly form = inject(FormBuilder).nonNullable.group({
    subject: ['', [Validators.required, Validators.maxLength(180)]],
    description: ['', [Validators.required, Validators.maxLength(8000)]],
    type: this.types.includes(this.route.snapshot.queryParamMap.get('type') ?? '') ? this.route.snapshot.queryParamMap.get('type')! : 'Incident',
    categoryId: ['', Validators.required], impact: 'Medium', urgency: 'Medium'
  });
  constructor() { super(); void this.initialize(); }
  initialize() {
    return this.load(async () => {
      this.categories.set(await this.api.get<Option[]>('ticket-categories'));
      if (this.id) this.form.patchValue((await this.api.get<TicketDetail>('tickets/' + this.id)).ticket);
    });
  }
  submit() {
    if (this.form.invalid) return;
    void this.save(async () => {
      const t = await this.api.send<Ticket>(this.id ? 'PUT' : 'POST', this.id ? 'tickets/' + this.id : 'tickets', this.form.getRawValue());
      await this.router.navigate(['/tickets', t.id]);
    }, this.id ? 'Ticket updated' : 'Ticket created');
  }
}

@Component({
  selector: 'sf-activity', imports: [DatePipe],
  template: `
  <section class="panel"><h2>Activity history</h2>
    <ol class="timeline">
      @for (item of activity(); track item.id) {
        <li><strong>{{human(item.action)}}</strong><time>{{item.at | date:'medium'}}</time>
          @if (item.previousValue || item.newValue) {<p>{{human(item.previousValue || 'Initial')}} → {{human(item.newValue || 'Cleared')}}</p>}
        </li>
      } @empty {<li class="muted">No activity recorded.</li>}
    </ol>
  </section>`
})
export class Activity {
  readonly activity = input<Audit[]>([]);
  readonly human = human;
}

@Component({
  imports: [DatePipe, DecimalPipe, RouterLink, ReactiveFormsModule, MatButtonModule, Feedback, Activity],
  template: `
  <a class="back-link" routerLink="/tickets">All tickets</a>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh()"/>
  @if (data(); as d) {
    <header class="page-header"><div><p class="eyebrow" [title]="d.ticket.number">{{d.ticket.number}}</p>
      <h1>{{assignmentPage ? 'Ticket assignment' : d.ticket.subject}}</h1>
      <p>{{assignmentPage ? d.ticket.subject : human(d.ticket.type)}}</p></div><div class="actions">
      @if (assignmentPage) { <a mat-button [routerLink]="['/tickets', id]">Back to ticket</a> }
      @else {
        @if (canEdit(d.ticket)) { <a mat-stroked-button [routerLink]="['/tickets', id, 'edit']">Edit</a> }
        @if (auth.can(...managers) && active(d.ticket)) { <a mat-flat-button [routerLink]="['/tickets', id, 'assign']">Assign ticket</a> }
      }
    </div></header>
    @if (assignmentPage) {
      <section class="panel form-panel"><h2>Assign engineer</h2>
        @if (active(d.ticket)) {
        <form class="stack" [formGroup]="assignment" (ngSubmit)="assign()">
          <label>Support engineer<select aria-label="Support engineer" formControlName="engineerId" required><option value="">Select engineer</option>
            @for (person of engineers(); track person.id) {<option [value]="person.id">{{person.displayName}}</option>}</select></label>
          <label>Support group<select aria-label="Support group" formControlName="supportGroupId" required><option value="">Select support group</option>
            @for (group of groups(); track group.id) {<option [value]="group.id">{{group.name}}</option>}</select></label>
          <div><button mat-flat-button type="submit" [disabled]="assignment.invalid || saving()">Save assignment</button></div>
        </form>
        } @else { <div class="empty">Only active tickets can be assigned.</div> }
      </section>
    } @else {
      <div class="detail-grid">
        <div class="stack">
          <section class="panel"><div class="section-heading"><h2>Overview</h2><span class="tag" [attr.data-status]="d.ticket.status">{{human(d.ticket.status)}}</span></div>
            <p class="preserve">{{d.ticket.description}}</p><dl class="details">
              <div><dt>Created</dt><dd>{{d.ticket.createdAt | date:'medium'}}</dd></div>
              <div><dt>Priority</dt><dd>{{d.ticket.priority}}</dd></div>
              <div><dt>Category</dt><dd>{{optionName(categories(), d.ticket.categoryId)}}</dd></div>
              <div><dt>Requester</dt><dd>{{d.ticket.requesterId === auth.user()?.id ? 'You' : d.ticket.requesterId}}</dd></div>
              <div><dt>Engineer</dt><dd>{{engineerName(d.ticket.engineerId)}}</dd></div>
              <div><dt>Support group</dt><dd>{{optionName(groups(), d.ticket.supportGroupId)}}</dd></div>
              <div><dt>Impact / urgency</dt><dd>{{d.ticket.impact}} / {{d.ticket.urgency}}</dd></div>
              @if (d.ticket.firstResponseAt) {<div><dt>First response</dt><dd>{{d.ticket.firstResponseAt | date:'medium'}}</dd></div>}
              @if (d.ticket.resolvedAt) {<div><dt>Resolved</dt><dd>{{d.ticket.resolvedAt | date:'medium'}}</dd></div>}
              @if (d.ticket.closedAt) {<div><dt>Closed</dt><dd>{{d.ticket.closedAt | date:'medium'}}</dd></div>}
            </dl>
            @if (d.ticket.resolutionNotes) { <h3>Resolution notes</h3><p class="preserve">{{d.ticket.resolutionNotes}}</p> }
          </section>
          <section class="panel"><h2>Comments</h2>
            <ol class="timeline">@for (comment of d.comments; track comment.id) {
              <li><strong>{{comment.actorId === auth.user()?.id ? 'You' : (comment.actorId === d.ticket.requesterId ? 'Requester' : 'Service team')}}</strong>
                <time>{{comment.at | date:'medium'}}</time><p class="preserve">{{comment.text}}</p></li>
            } @empty {<li class="muted">No comments yet.</li>}</ol>
            @if (d.ticket.status !== 'Closed' && d.ticket.status !== 'Cancelled') {
              <form class="stack" [formGroup]="comment" (ngSubmit)="postComment()">
                <label>Add a comment<textarea formControlName="text" rows="3" maxlength="4000" required></textarea></label>
                <div><button mat-stroked-button type="submit" [disabled]="comment.invalid || saving()">Post comment</button></div>
              </form>
            }
          </section>
          <sf-activity [activity]="d.activity"/>
        </div>
        <div class="stack">
          <section class="panel"><h2>SLA targets</h2>
            @for (cycle of cycles(); track cycle.cycle) {
              <h3>Cycle {{cycle.cycle}} · {{cycle.appliedPriority}}</h3>
              @for (entry of [{name:'First response',target:cycle.response},{name:'Resolution',target:cycle.resolution}]; track entry.name) {
                <div class="sla-target"><div><strong>{{entry.name}}</strong><span class="tag" [attr.data-status]="entry.target.status">{{human(entry.target.status)}}</span></div>
                  <small>Due {{entry.target.deadline | date:'medium'}}</small>
                  @if (entry.target.actualMinutes !== null) {<small>{{entry.target.actualMinutes | number:'1.0-1'}} min elapsed</small>}
                  @else if (entry.target.remainingMinutes !== null) {
                    @let minutes = entry.target.remainingMinutes;
                    <small>{{(minutes < 0 ? -minutes : minutes) | number:'1.0-1'}} min {{minutes < 0 ? 'overdue' : 'remaining'}}</small>
                  }
                </div>
              }
            }
          </section>
          @if (transitions(d.ticket).length || (canWork(d.ticket) && active(d.ticket))) {
          <section class="panel"><h2>Workflow actions</h2>
            @if (transitions(d.ticket).length) {
            <form class="stack" [formGroup]="move" (ngSubmit)="transition()">
              <label>Next status<select aria-label="Next status" formControlName="status" required><option value="">Select status</option>@for (s of transitions(d.ticket); track s) {<option [value]="s">{{d.ticket.status === 'Resolved' && s === 'InProgress' ? 'Reopen' : human(s)}}</option>}</select></label>
              @if (move.controls.status.value === 'Resolved') {<label>Resolution notes<textarea formControlName="notes" rows="3" maxlength="4000" required></textarea></label>}
              <button mat-flat-button type="submit" [disabled]="move.invalid || saving() || (move.controls.status.value === 'Resolved' && !move.controls.notes.value.trim())">Update status</button>
            </form>
            }
            @if (canWork(d.ticket) && active(d.ticket)) {
              <form class="stack secondary-form" [formGroup]="priorityForm" (ngSubmit)="setPriority()">
                <label>Priority<select aria-label="Priority" formControlName="priority">@for (p of priorities; track p) {<option [value]="p">{{p}}</option>}</select></label>
                <button mat-stroked-button type="submit" [disabled]="saving() || priorityForm.controls.priority.value === d.ticket.priority">Update priority</button>
              </form>
            }
          </section>
          }
        </div>
      </div>
    }
  }`
})
export class TicketPage extends Screen {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly auth = inject(Session);
  readonly managers = managers;
  readonly id = this.route.snapshot.paramMap.get('id')!;
  readonly assignmentPage = !!this.route.snapshot.data['assignment'];
  readonly path = 'tickets/' + this.id;
  readonly data = signal<TicketDetail | null>(null);
  readonly cycles = signal<Sla[]>([]);
  readonly groups = signal<Option[]>([]);
  readonly categories = signal<Option[]>([]);
  readonly engineers = signal<DirectoryEntry[]>([]);
  readonly human = human;
  readonly priorities = priorities;
  readonly move = this.fb.group({ status: ['', Validators.required], notes: [''] });
  readonly priorityForm = this.fb.group({ priority: 'P3' });
  readonly assignment = this.fb.group({ engineerId: ['', Validators.required], supportGroupId: ['', Validators.required] });
  readonly comment = this.fb.group({ text: ['', [Validators.required, Validators.maxLength(4000)]] });
  constructor() { super(); void this.refresh(); }
  refresh() { return this.load(() => this.fetch()); }
  private async fetch() {
    const [detail, cycles, groups, categories, directory] = await Promise.all([
      this.api.get<TicketDetail>(this.path), this.api.get<Sla[]>(this.path + '/sla'), this.api.get<Option[]>('support-groups'),
      this.api.get<Option[]>('ticket-categories'), this.auth.can(...operators) ? this.api.get<DirectoryEntry[]>('directory') : Promise.resolve([])
    ]);
    this.data.set(detail);
    this.cycles.set(cycles);
    this.groups.set(groups);
    this.categories.set(categories);
    this.engineers.set(directory.filter(p => p.roles.includes('Support Engineer')));
    this.priorityForm.controls.priority.setValue(detail.ticket.priority);
    this.assignment.patchValue({ engineerId: detail.ticket.engineerId ?? '', supportGroupId: detail.ticket.supportGroupId ?? '' });
  }
  active(t: Ticket) { return !['Resolved', 'Closed', 'Cancelled'].includes(t.status); }
  canEdit(t: Ticket) { return t.status === 'Open' && (this.auth.can(...managers) || t.requesterId === this.auth.user()?.id); }
  canWork(t: Ticket) { return this.auth.can(...managers) || (this.auth.can('Support Engineer') && t.engineerId === this.auth.user()?.id); }
  transitions(t: Ticket): string[] {
    const allowed: Record<string, string[]> = { Open: ['Cancelled'], Assigned: ['InProgress', 'Cancelled'],
      InProgress: ['Pending', 'Resolved', 'Cancelled'], Pending: ['InProgress', 'Cancelled'], Resolved: ['Closed', 'InProgress'] };
    if (this.canWork(t)) return allowed[t.status] ?? [];
    return t.requesterId === this.auth.user()?.id && ['Open', 'Resolved'].includes(t.status) ? allowed[t.status] : [];
  }
  optionName(options: Option[], id: string | null) { return options.find(o => o.id === id)?.name ?? '—'; }
  engineerName(id: string | null) { return id ? this.engineers().find(e => e.id === id)?.displayName ?? 'Assigned' : 'Unassigned'; }
  assign() {
    if (this.assignment.invalid) return;
    void this.save(async () => {
      await this.api.send('PUT', this.path + '/assignment', this.assignment.getRawValue());
      await this.router.navigate(['/tickets', this.id]);
    }, 'Assignment saved');
  }
  transition() {
    if (this.move.invalid) return;
    const body = this.move.getRawValue();
    void this.save(async () => {
      await this.api.send('POST', this.path + '/transitions', body);
      this.move.reset();
      await this.fetch();
    }, 'Ticket status updated', ['Closed', 'Cancelled'].includes(body.status) ? 'Confirm this ticket status change?' : undefined);
  }
  setPriority() {
    void this.save(async () => { await this.api.send('PUT', this.path + '/priority', this.priorityForm.getRawValue()); await this.fetch(); }, 'Priority updated');
  }
  postComment() {
    if (this.comment.invalid) return;
    void this.save(async () => {
      await this.api.send('POST', this.path + '/comments', this.comment.getRawValue());
      this.comment.reset();
      await this.fetch();
    }, 'Comment added');
  }
}
