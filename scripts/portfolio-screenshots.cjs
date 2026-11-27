const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { randomUUID } = require('node:crypto');
const { parseEnv } = require('node:util');

const root = path.resolve(__dirname, '..');
const browser = path.join(root, '.local', 'browser');
const settings = parseEnv(fs.readFileSync(path.join(root, '.env'), 'utf8'));
const { chromium } = require(path.join(browser, 'node_modules', 'playwright-core'));
const executablePath = process.env.SERVICEFLOW_CHROMIUM || [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'
].find(file => fs.existsSync(file));
const web = process.env.SERVICEFLOW_WEB_URL || 'http://localhost:4200';
const api = process.env.SERVICEFLOW_API_URL || 'http://localhost:5080';
const output = path.join(root, 'docs', 'screenshots');
const scratch = path.join(browser, 'tmp');

async function capture() {
  assert.ok(executablePath, 'Configure SERVICEFLOW_CHROMIUM for your browser.');
  assert.match(settings.SERVICEFLOW_ADMIN_EMAIL, /\.test$/i, 'Use a synthetic administrator email for public screenshots.');
  fs.mkdirSync(output, { recursive: true });
  fs.mkdirSync(scratch, { recursive: true });
  const context = await chromium.launchPersistentContext(path.join(browser, 'portfolio-' + randomUUID()), {
    executablePath, headless: true, viewport: { width: 1440, height: 920 },
    env: { ...process.env, TMP: scratch, TEMP: scratch, TMPDIR: scratch }
  });
  try {
    const page = context.pages()[0] ?? await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    const role = (name, text) => page.getByRole(name, { name: text, exact: true });
    const shot = async name => {
      await page.evaluate(() => document.fonts.ready);
      await page.screenshot({ path: path.join(output, name + '.png'), animations: 'disabled', fullPage: true });
    };
    async function open(link, targetRole, targetText, name, mobile = false) {
      if (mobile) await role('button', 'Menu').click();
      await role('link', link).click();
      await role(targetRole, targetText).waitFor();
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), mobile ? 390 : 1440);
      if (name) await shot(name);
    }

    await page.goto(web);
    await role('heading', 'Sign in').waitFor();
    await shot('01-login');
    await page.getByLabel('Email address').fill(settings.SERVICEFLOW_ADMIN_EMAIL);
    await page.getByLabel('Password').fill(settings.SERVICEFLOW_ADMIN_PASSWORD);
    await role('button', 'Sign in').click();
    await role('heading', 'Ticket trend').waitFor();
    await page.locator('mat-snack-bar-container').waitFor({ state: 'visible' });
    await role('button', 'Dismiss').click();
    await page.locator('mat-snack-bar-container').waitFor({ state: 'hidden' });
    await page.getByText('Completed within SLA', { exact: true }).waitFor();
    await shot('02-dashboard');
    await open('All Tickets', 'table', 'Tickets', '03-ticket-management');
    await open('VPN access unavailable', 'heading', 'VPN access unavailable', '04-ticket-details');
    await page.getByText(/min overdue/).first().waitFor();
    await open('SLA Management', 'table', 'Active SLA targets', '05-sla-monitoring');
    await open('Change Requests', 'table', 'Change requests', '06-change-requests');
    await open('Reports', 'heading', 'Engineer workload', '07-reports');
    await open('Audit Logs', 'table', 'Audit logs', '08-audit-logs');
    await open('User Management', 'table', 'Users', '09-user-management');
    await page.setViewportSize({ width: 390, height: 844 });
    await open('Dashboard', 'heading', 'Ticket trend', '11-mobile-dashboard', true);
    await open('All Tickets', 'table', 'Tickets', '12-mobile-ticket-management', true);
    await role('button', 'Sign out').click();
    await role('heading', 'Sign in').waitFor();
    await page.setViewportSize({ width: 1440, height: 920 });
    await page.goto(new URL('/swagger/index.html', api).href);
    await page.locator('.info .title').filter({ hasText: 'ServiceFlow API' }).waitFor();
    assert.equal(await page.locator('.opblock').count() > 30, true);
    await page.screenshot({ path: path.join(output, '10-swagger-api.png'), animations: 'disabled' });
    assert.deepEqual(errors, []);
    console.log('Captured 10 desktop and 2 mobile Chromium screenshots.');
  } finally {
    await context.close();
  }
}

capture().catch(error => {
  const secrets = [settings.SERVICEFLOW_ADMIN_PASSWORD].filter(Boolean);
  console.error(secrets.reduce((message, secret) => message.replaceAll(secret, '[redacted]'), String(error.stack ?? error)));
  process.exitCode = 1;
});
