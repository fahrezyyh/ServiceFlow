const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { parseEnv } = require('node:util');
const { randomUUID } = require('node:crypto');

const root = path.resolve(__dirname, '..');
const local = path.join(root, '.local', 'browser');
const settings = parseEnv(fs.readFileSync(path.join(root, '.env'), 'utf8'));
const { chromium } = require(path.join(local, 'node_modules', 'playwright-core'));
const executablePath = process.env.SERVICEFLOW_CHROMIUM || [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'
].find(file => fs.existsSync(file));
const appUrl = process.env.SERVICEFLOW_WEB_URL || 'http://localhost:4200';
const demoPassword = settings.SERVICEFLOW_DEMO_PASSWORD;

async function run() {
  assert.ok(demoPassword, 'Enable demo accounts before running the browser smoke test.');
  assert.ok(executablePath, 'Set SERVICEFLOW_CHROMIUM to your installed Chromium executable.');
  const readiness = await fetch(new URL('/health/ready', appUrl));
  assert.equal(readiness.status, 200);
  assert.equal((await readiness.json()).status, 'ready');

  const scratch = path.join(local, 'tmp');
  fs.mkdirSync(scratch, { recursive: true });
  const profile = path.join(local, 'profile-' + randomUUID());
  const context = await chromium.launchPersistentContext(profile, {
    executablePath, headless: true, viewport: { width: 1440, height: 920 },
    env: { ...process.env, TMP: scratch, TEMP: scratch, TMPDIR: scratch }
  });
  try {
    const page = context.pages()[0] ?? await context.newPage();
    page.setDefaultTimeout(18000);
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('dialog', dialog => dialog.accept());
    const heading = name => page.getByRole('heading', { name, exact: true });
    const button = name => page.getByRole('button', { name, exact: true });
    const link = name => page.getByRole('link', { name, exact: true });
    const label = name => page.getByLabel(name, { exact: true });
    const demoLogin = localPart => login(localPart + '@demo.example.test', demoPassword);
    async function login(email, password) {
      await heading('Sign in').waitFor();
      await label('Email address').fill(email);
      await label('Password').fill(password);
      await button('Sign in').click();
      await heading('Operations dashboard').waitFor();
      await heading('Ticket trend').waitFor();
    }
    async function signOut() {
      await button('Sign out').click();
      await heading('Sign in').waitFor();
    }
    async function move(state, notesLabel, notes) {
      await label('Next status').selectOption(state);
      if (notesLabel) await label(notesLabel).fill(notes);
      const saved = page.waitForResponse(r => r.url().endsWith('/transitions') && r.request().method() === 'POST');
      await button('Update status').click();
      assert.equal((await saved).status(), 200);
    }

    await page.goto(appUrl);
    await login(settings.SERVICEFLOW_ADMIN_EMAIL, settings.SERVICEFLOW_ADMIN_PASSWORD);
    await page.screenshot({ path: path.join(local, 'dashboard.png') });
    await link('Create ticket').click();
    const ticket = 'Browser smoke incident ' + randomUUID().slice(0, 8);
    await label('Subject').fill(ticket);
    await label('Description').fill('Synthetic workflow verification.');
    await label('Category').selectOption({ index: 1 });
    await button('Create ticket').click();
    await heading(ticket).waitFor();
    await link('Assign ticket').click();
    await label('Support engineer').selectOption({ label: 'Alex Engineer' });
    await label('Support group').selectOption({ label: 'Service Desk' });
    await button('Save assignment').click();
    await heading(ticket).waitFor();

    await link('Change Requests').click();
    await link('Create change').click();
    const change = 'Browser smoke change ' + randomUUID().slice(0, 8);
    await label('Title').fill(change);
    await label('Description').fill('Synthetic change approval verification.');
    await label('Service').selectOption({ index: 1 });
    for (const name of ['Business impact', 'Technical impact', 'Implementation plan', 'Rollback plan']) {
      await label(name).fill('Synthetic ' + name.toLowerCase());
    }
    await button('Save draft').click();
    await heading(change).waitFor();
    await move('Submitted');
    await heading('Risk assessment').waitFor();
    await label('Risk').selectOption('High');
    const assessed = page.waitForResponse(r => r.url().endsWith('/assessment') && r.request().method() === 'PUT');
    await button('Save assessment').click();
    assert.equal((await assessed).status(), 200);
    await page.getByText('Risk assessment updated', { exact: true }).waitFor();
    await label('Next status').selectOption('UnderReview');
    await label('Approver').selectOption({ label: 'Jordan Approver' });
    const reviewed = page.waitForResponse(r => r.url().endsWith('/transitions') && r.request().method() === 'POST');
    await button('Update status').click();
    assert.equal((await reviewed).status(), 200);
    await signOut();

    await demoLogin('engineer');
    await link('Notifications').click();
    await heading('Inbox').waitFor();
    await button('Mark as read').first().click();
    await page.getByText('Marked as read', { exact: true }).waitFor();
    await link('All Tickets').click();
    await link(ticket).waitFor();
    await link(ticket).click();
    await move('InProgress');
    await move('Pending');
    await page.getByText('Paused', { exact: true }).waitFor();
    await move('InProgress');
    await move('Resolved', 'Resolution notes', 'Synthetic recovery verified.');
    await page.getByText('Synthetic recovery verified.', { exact: true }).waitFor();
    await signOut();

    await demoLogin('approver');
    await link('Approvals').click();
    await link(change).waitFor();
    await link(change).click();
    await move('Approved', 'Decision notes', 'Reviewed the test plan and rollback.');
    await page.getByText('Reviewed the test plan and rollback.', { exact: true }).waitFor();
    await signOut();

    await login(settings.SERVICEFLOW_ADMIN_EMAIL, settings.SERVICEFLOW_ADMIN_PASSWORD);
    await link('All Tickets').click();
    await link(ticket).click();
    await move('Closed');
    await page.locator('.tag[data-status="Closed"]').waitFor();
    await link('Reports').click();
    await heading('Operational reports').waitFor();
    await heading('SLA performance').waitFor();
    await link('Audit Logs').click();
    await heading('Recorded activity').waitFor();
    await link('User Management').click();
    await page.getByRole('table', { name: 'Users' }).waitFor();

    await page.setViewportSize({ width: 390, height: 844 });
    await button('Menu').click();
    await link('Dashboard').click();
    await heading('Operations dashboard').waitFor();
    await heading('Ticket trend').waitFor();
    assert.deepEqual(errors, []);
    await signOut();
    console.log('Browser smoke passed: authentication, dashboard, ticket lifecycle, notification, SLA pause/resume, change approval, reports, audit, users and mobile navigation.');
  } finally {
    await context.close();
  }
}

run().catch(error => {
  const redact = [settings.SERVICEFLOW_ADMIN_PASSWORD, demoPassword].filter(Boolean);
  const message = redact.reduce((text, secret) => text.replaceAll(secret, '[redacted]'), String(error.stack ?? error));
  console.error(message);
  process.exitCode = 1;
});
