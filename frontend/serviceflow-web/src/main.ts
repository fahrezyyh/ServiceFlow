import { Component, inject, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, Router, RouterLink, RouterLinkActive, RouterOutlet, CanActivateFn } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatSnackBarModule } from '@angular/material/snack-bar';
import { Api, Session, Person, bearer, managers, operators } from './api';
import { Screen, Feedback } from './ui';
import { DashboardPage } from './dashboard';
import { TicketPage, TicketListPage, TicketFormPage } from './tickets';
import { ChangePage, ChangeListPage, ChangeFormPage } from './changes';
import { SlaPage, PoliciesPage, AuditPage, NotificationsPage, UsersPage } from './administration';

const guard: CanActivateFn = route => {
  const auth = inject(Session);
  const router = inject(Router);
  if (!auth.user()) return router.createUrlTree(['/login']);
  const roles: string[] | undefined = route.data['roles'];
  return !roles || auth.can(...roles) ? true : router.createUrlTree(['/']);
};

@Component({
  imports: [ReactiveFormsModule, MatButtonModule, Feedback],
  template: `
  <main class="login">
    <section class="login-brand">
      <div class="brand"><span class="brand-mark">SF</span><span>ServiceFlow<small>IT SERVICE MANAGEMENT</small></span></div>
      <div><p class="eyebrow">Operations workspace</p><h1>IT service and<br>change management</h1>
      <p>Track incidents, manage service commitments, and coordinate change approvals.</p></div>
      <span class="login-credit">Independent software engineering portfolio · Fahrezy H</span>
    </section>
    <section class="login-form"><div>
      <h2>Sign in</h2><p class="muted">Use your ServiceFlow account to access the workspace.</p>
      <form [formGroup]="form" (ngSubmit)="submit()" class="stack">
        <label>Email address<input formControlName="email" type="email" autocomplete="username" placeholder="you@example.test"></label>
        <label>Password<input formControlName="password" type="password" autocomplete="current-password"></label>
        <button mat-flat-button type="submit" [disabled]="form.invalid || saving()">{{saving() ? 'Signing in…' : 'Sign in'}}</button>
      </form>
      <sf-feedback [error]="error()"/>
    </div></section>
  </main>`
})
class LoginPage extends Screen {
  private readonly auth = inject(Session);
  private readonly router = inject(Router);
  readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]], password: ['', Validators.required]
  });
  submit() {
    if (this.form.invalid) return;
    const { email, password } = this.form.getRawValue();
    void this.save(async () => { await this.auth.login(email, password); await this.router.navigateByUrl('/'); }, 'Signed in');
  }
}

@Component({
  imports: [MatButtonModule, Feedback, RouterLink],
  template: `
    <header class="page-header"><div><p class="eyebrow">Workspace</p><h1>Settings</h1><p>View your account and available administration tools.</p></div></header>
    <sf-feedback [error]="error()" [loading]="loading()" [retryable]="true" (retry)="refresh()"/>
    @if (person(); as p) {
      <section class="panel"><h2>Your account</h2><dl class="details">
       <div><dt>Name</dt><dd>{{p.displayName}}</dd></div><div><dt>Email</dt><dd>{{p.email}}</dd></div>
       <div><dt>Role</dt><dd>{{p.roles.join(', ')}}</dd></div><div><dt>Status</dt><dd>{{p.active ? 'Active' : 'Inactive'}}</dd></div>
      </dl></section>
      @if (auth.can(...managers)) { <a mat-stroked-button routerLink="/sla/policies">Manage SLA policies</a> }
    }`
})
class SettingsPage extends Screen {
  readonly auth = inject(Session);
  readonly managers = managers;
  private readonly api = inject(Api);
  readonly person = signal<Person | null>(null);
  constructor() { super(); void this.refresh(); }
  refresh() { return this.load(async () => { this.person.set(await this.api.get<Person>('auth/me')); }); }
}

@Component({
  selector: 'sf-root', imports: [RouterOutlet, RouterLink, RouterLinkActive, MatButtonModule, MatSnackBarModule, Feedback],
  template: `
    @if (auth.user(); as user) {
      <div class="app-shell">
        <aside class="sidebar" [class.expanded]="menu()">
          <a routerLink="/" class="brand" (click)="menu.set(false)"><span class="brand-mark">SF</span><span>ServiceFlow<small>IT SERVICE MANAGEMENT</small></span></a>
          @for (group of navigation; track group.name) {
            @if (showGroup(group.links)) {
              <nav [attr.aria-label]="group.name"><p>{{group.name}}</p>
                @for (item of group.links; track item.path) {
                  @if (!item.roles || auth.can(...item.roles)) {
                    <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{exact: item.path === '/'}"
                      ariaCurrentWhenActive="page" (click)="menu.set(false)"><span class="nav-icon" aria-hidden="true">{{item.icon}}</span>{{item.name}}</a>
                  }
                }
              </nav>
            }
          }
          <div class="workspace"><span class="workspace-dot"></span> Service Operations</div>
        </aside>
        <div class="main-frame">
          <header class="topbar">
            <button class="mobile-menu" mat-button type="button" (click)="menu.update(v => !v)" [attr.aria-expanded]="menu()">Menu</button>
            <span class="topbar-label">Service Operations</span>
            <div class="identity"><span class="avatar">{{user.displayName.slice(0, 1)}}</span>
              <span><strong>{{user.displayName}}</strong><small>{{user.roles.join(', ')}}</small></span>
              <button mat-button (click)="logout()" [disabled]="saving()">Sign out</button>
            </div>
          </header>
          <main class="content"><sf-feedback [error]="error()"/><router-outlet/></main>
        </div>
      </div>
    } @else { <router-outlet/> }
  `
})
class App extends Screen {
  readonly auth = inject(Session);
  readonly menu = signal(false);
  readonly navigation = [
    { name: 'Operations', links: [
      { path: '/', name: 'Dashboard', icon: '◫' }, { path: '/tickets', name: 'All Tickets', icon: '▤' },
      { path: '/incidents', name: 'Incidents', icon: '◇' }, { path: '/service-requests', name: 'Service Requests', icon: '⊞' },
      { path: '/sla', name: 'SLA Management', icon: '◷', roles: operators }
    ] },
    { name: 'Change management', links: [
      { path: '/changes', name: 'Change Requests', icon: '↻' }, { path: '/approvals', name: 'Approvals', icon: '✓', roles: ['Approver'] },
      { path: '/reports', name: 'Reports', icon: '▥' }
    ] },
    { name: 'Workspace', links: [
      { path: '/notifications', name: 'Notifications', icon: '◌' }, { path: '/audit', name: 'Audit Logs', icon: '≡', roles: managers },
      { path: '/users', name: 'User Management', icon: '◎', roles: ['Administrator'] }, { path: '/settings', name: 'Settings', icon: '⚙' }
    ] }
  ];
  showGroup(links: { roles?: string[] }[]) { return links.some(x => !x.roles || this.auth.can(...x.roles)); }
  logout() { void this.save(() => this.auth.logout(), 'Signed out'); }
}

bootstrapApplication(App, {
  providers: [
    provideHttpClient(withInterceptors([bearer])),
    provideRouter([
      { path: 'login', component: LoginPage },
      { path: '', canActivate: [guard], component: DashboardPage },
      { path: 'reports', canActivate: [guard], component: DashboardPage, data: { reports: true } },
      { path: 'tickets', canActivate: [guard], component: TicketListPage },
      { path: 'incidents', canActivate: [guard], component: TicketListPage, data: { type: 'Incident' } },
      { path: 'service-requests', canActivate: [guard], component: TicketListPage, data: { type: 'ServiceRequest' } },
      { path: 'tickets/new', canActivate: [guard], component: TicketFormPage },
      { path: 'tickets/:id/edit', canActivate: [guard], component: TicketFormPage },
      { path: 'tickets/:id/assign', canActivate: [guard], component: TicketPage, data: { assignment: true, roles: managers } },
      { path: 'tickets/:id', canActivate: [guard], component: TicketPage },
      { path: 'changes', canActivate: [guard], component: ChangeListPage },
      { path: 'approvals', canActivate: [guard], component: ChangeListPage, data: { approvals: true, roles: ['Approver'] } },
      { path: 'changes/new', canActivate: [guard], component: ChangeFormPage },
      { path: 'changes/:id/edit', canActivate: [guard], component: ChangeFormPage },
      { path: 'changes/:id', canActivate: [guard], component: ChangePage },
      { path: 'sla', canActivate: [guard], component: SlaPage, data: { roles: operators } },
      { path: 'sla/policies', canActivate: [guard], component: PoliciesPage, data: { roles: managers } },
      { path: 'notifications', canActivate: [guard], component: NotificationsPage },
      { path: 'audit', canActivate: [guard], component: AuditPage, data: { roles: managers } },
      { path: 'users', canActivate: [guard], component: UsersPage, data: { roles: ['Administrator'] } },
      { path: 'settings', canActivate: [guard], component: SettingsPage },
      { path: '**', redirectTo: '' }
    ])
  ]
}).catch(error => console.error(error));
