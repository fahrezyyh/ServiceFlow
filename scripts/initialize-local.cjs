const fs = require('node:fs');
const path = require('node:path');
const { randomBytes } = require('node:crypto');
const accept = process.argv.includes('--accept-sql-server-eula');
const demo = process.argv.includes('--enable-demo');
const secret = () => 'Sf9!' + randomBytes(48).toString('hex').slice(0, 64);
const file = path.join(__dirname, '..', '.env');
if (!fs.existsSync(file)) {
  if (!accept) throw new Error('Review the Microsoft SQL Server EULA before passing --accept-sql-server-eula.');
  fs.writeFileSync(file, [
    'ACCEPT_EULA=Y',
    'MSSQL_SA_PASSWORD=' + secret(),
    'SERVICEFLOW_JWT_KEY=' + secret(),
    'SERVICEFLOW_ADMIN_EMAIL=admin@example.test',
    'SERVICEFLOW_ADMIN_PASSWORD=' + secret(),
    'SERVICEFLOW_DEMO=' + demo,
    'SERVICEFLOW_DEMO_PASSWORD=' + (demo ? secret() : ''),
    ''
  ].join('\n'), { flag: 'wx' });
}
else if (demo) {
  const text = fs.readFileSync(file, 'utf8');
  const settings = require('node:util').parseEnv(text);
  const updated = text.split(/\r?\n/).filter(line => !/^SERVICEFLOW_DEMO(?:_PASSWORD)?=/.test(line));
  updated.push('SERVICEFLOW_DEMO=true', 'SERVICEFLOW_DEMO_PASSWORD=' + (settings.SERVICEFLOW_DEMO_PASSWORD || secret()), '');
  fs.writeFileSync(file, updated.join('\n'));
}
