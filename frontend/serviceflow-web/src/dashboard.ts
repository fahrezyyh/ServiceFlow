import { DatePipe, DecimalPipe, KeyValuePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { Api, Dashboard, DirectoryEntry, Option, Session, human, operators, priorities } from './api';
import { Screen, Feedback } from './ui';

@Component({
  imports: [DatePipe, DecimalPipe, KeyValuePipe, MatButtonModule, ReactiveFormsModule, RouterLink, Feedback],
  template: `
  <header class="page-header">
    <div><p class="eyebrow">Service operations</p><h1>{{reports ? 'Operational reports' : 'Operations dashboard'}}</h1>
      <p>{{reports ? 'Filter ticket volume, service levels, and change activity.' : 'Monitor ticket activity, service levels, and upcoming changes.'}}</p></div>
    @if (!reports) { <a mat-flat-button routerLink="/tickets/new">Create ticket</a> }
  </header>
  <form class="filters panel" [formGroup]="filters" (ngSubmit)="refresh()" aria-label="Reporting filters">
    <label>From<input type="date" formControlName="from"></label><label>Through<input type="date" formControlName="to"></label>
    <label>Priority<select aria-label="Priority" formControlName="priority"><option value="">All priorities</option>@for (p of priorities; track p) {<option [value]="p">{{p}}</option>}</select></label>
    <label>Category<select aria-label="Category" formControlName="categoryId"><option value="">All categories</option>@for (c of categories(); track c.id) {<option [value]="c.id">{{c.name}}</option>}</select></label>
    @if (directory().length) {<label>Engineer<select aria-label="Engineer" formControlName="engineerId"><option value="">All engineers</option>@for (e of directory(); track e.id) {<option [value]="e.id">{{e.displayName}}</option>}</select></label>}
    <button mat-flat-button type="submit" [disabled]="loading()">Apply filters</button><button mat-button type="button" (click)="reset()" [disabled]="loading()">Reset</button>
  </form>
  <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="initialize()"/>
  @if (data(); as d) {
    <div class="metrics">
      <article class="metric"><span>Total tickets</span><strong>{{d.totalTickets}}</strong><small>{{d.openTickets}} open · {{d.inProgressTickets}} in progress</small></article>
      <article class="metric"><span>Critical incidents</span><strong [class.danger]="d.criticalIncidents > 0">{{d.criticalIncidents}}</strong><small>P1 incidents in the selected period</small></article>
      <article class="metric"><span>Completed within SLA</span><strong>{{d.slaAchievementPercent === null ? '—' : ((d.slaAchievementPercent | number:'1.0-1') + '%')}}</strong><small>{{d.slaBreaches}} breached cycles</small></article>
      <article class="metric"><span>Pending changes</span><strong>{{d.pendingChanges}}</strong><small>{{d.approvedChanges}} approved · {{d.upcomingChanges}} upcoming</small></article>
    </div>

    <div class="dashboard-grid">
      <section class="panel chart-panel">
        <header class="section-heading"><div><h2>Ticket trend</h2><p>Tickets created per UTC day</p></div></header>
        @if (d.ticketTrend.length) {
          <div class="chart-scroll"><div class="chart" role="list" aria-label="Daily tickets created">
            @for (entry of d.ticketTrend; track entry.date) {
              <div class="chart-column" role="listitem"><span>{{entry.count}}</span><div class="chart-bar" [style.height.%]="100 * entry.count / trendMaximum(d)"></div>
                <small>{{entry.date | date:'MMM d':'UTC'}}</small></div>
            }
          </div></div>
        } @else { <div class="empty">No ticket activity in this period.</div> }
      </section>
      <section class="panel">
        <header class="section-heading"><div><h2>SLA performance</h2><p>Response and resolution targets</p></div></header>
        <div class="distribution">
          @for (item of d.slaPerformance | keyvalue; track item.key) {
            <div class="distribution-row"><span>{{human(item.key)}}</span><strong>{{item.value}}</strong>
              <progress [max]="sum(d.slaPerformance)" [value]="item.value" [attr.aria-label]="human(item.key)" [class]="item.key.toLowerCase()"></progress></div>
          } @empty { <div class="empty">No SLA records in this period.</div> }
        </div>
        <dl class="details averages"><div><dt>Avg. response</dt><dd>{{d.averageResponseMinutes === null ? '—' : (d.averageResponseMinutes | number:'1.0-1') + ' min'}}</dd></div>
          <div><dt>Avg. resolution</dt><dd>{{d.averageResolutionMinutes === null ? '—' : (d.averageResolutionMinutes | number:'1.0-1') + ' min'}}</dd></div></dl>
      </section>
      <section class="panel"><header class="section-heading"><div><h2>Ticket status</h2><p>{{d.resolvedTickets}} resolved · {{d.closedTickets}} closed</p></div><a mat-button routerLink="/tickets">View tickets</a></header>
        <div class="distribution">@for (item of d.ticketStatuses | keyvalue; track item.key) {
          <div class="distribution-row"><span>{{human(item.key)}}</span><strong>{{item.value}}</strong><progress [max]="d.totalTickets" [value]="item.value" [attr.aria-label]="human(item.key)"></progress></div>
        } @empty { <div class="empty">No tickets.</div> }</div>
      </section>
      <section class="panel"><header class="section-heading"><div><h2>Change request status</h2><p>Changes by current stage</p></div><a mat-button routerLink="/changes">View changes</a></header>
        <div class="distribution">@for (item of d.changeStatuses | keyvalue; track item.key) {
          <div class="distribution-row"><span>{{human(item.key)}}</span><strong>{{item.value}}</strong><progress [max]="sum(d.changeStatuses)" [value]="item.value" [attr.aria-label]="human(item.key)"></progress></div>
        } @empty { <div class="empty">No changes.</div> }</div>
      </section>
    </div>
    <section class="panel"><h2>Engineer workload</h2><p class="muted">Active assigned tickets</p>
      @if (d.engineerWorkload.length) {
        <div class="table-scroll"><table aria-label="Engineer workload"><thead><tr><th>Engineer</th><th>Active tickets</th></tr></thead><tbody>
          @for (entry of d.engineerWorkload; track entry.engineerId) {
            <tr><td>{{engineerName(entry.engineerId)}}</td><td>{{entry.count}}</td></tr>
          }
        </tbody></table></div>
      } @else { <div class="empty">No active assignments.</div> }
    </section>
  }
  `
})
export class DashboardPage extends Screen {
  private readonly api = inject(Api);
  private readonly session = inject(Session);
  readonly reports = !!inject(ActivatedRoute).snapshot.data['reports'];
  readonly data = signal<Dashboard | null>(null);
  readonly categories = signal<Option[]>([]);
  readonly directory = signal<DirectoryEntry[]>([]);
  readonly filters = inject(FormBuilder).nonNullable.group({ from: '', to: '', priority: '', categoryId: '', engineerId: '' });
  readonly priorities = priorities;
  readonly human = human;

  constructor() { super(); void this.initialize(); }
  initialize() {
    return this.load(async () => {
      const [categories, directory] = await Promise.all([
        this.api.get<Option[]>('ticket-categories'),
        this.session.can(...operators) ? this.api.get<DirectoryEntry[]>('directory') : Promise.resolve([])
      ]);
      this.categories.set(categories);
      this.directory.set(directory.filter(p => p.roles.includes('Support Engineer')));
      await this.fetch();
    });
  }

  refresh() { return this.load(() => this.fetch()); }
  reset() { this.filters.reset(); void this.refresh(); }
  sum(values: Record<string, number>) { return Object.values(values).reduce((sum, count) => sum + count, 0); }
  trendMaximum(d: Dashboard) { return Math.max(1, ...d.ticketTrend.map(x => x.count)); }
  engineerName(id: string) { return this.directory().find(e => e.id === id)?.displayName ?? (this.session.user()?.id === id ? 'You' : 'Assigned engineer'); }

  private async fetch() {
    const values = this.filters.getRawValue();
    const through = values.to ? new Date(values.to + 'T00:00:00Z') : null;
    through?.setUTCDate(through.getUTCDate() + 1);
    this.data.set(await this.api.get<Dashboard>(this.reports ? 'reports' : 'dashboard', {
      ...values, from: values.from ? values.from + 'T00:00:00Z' : '', to: through?.toISOString()
    }));
  }
}
