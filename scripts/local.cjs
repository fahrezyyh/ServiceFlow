const { readFileSync, mkdirSync } = require('node:fs');
const { parseEnv } = require('node:util');
const { resolve } = require('node:path');
const { spawn } = require('node:child_process');

const cwd = resolve(__dirname, '..');
const local = resolve(cwd, '.local');
mkdirSync(local, { recursive: true });
const env = {
  ...process.env,
  DOTNET_CLI_HOME: resolve(local, 'dotnet'),
  NUGET_PACKAGES: resolve(local, 'nuget'),
  NUGET_HTTP_CACHE_PATH: resolve(local, 'nuget-http'),
  DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false',
};
const [mode, ...options] = process.argv.slice(2);
if (mode !== 'api' && mode !== 'test') throw new Error('Use mode api or test.');
if (mode === 'api' || !env.SERVICEFLOW_TEST_SQL) {
  const settings = parseEnv(readFileSync(resolve(cwd, '.env'), 'utf8'));
  const password = settings.MSSQL_SA_PASSWORD;
  if (!password) throw new Error('Set MSSQL_SA_PASSWORD in .env');
  const connection = 'Server=127.0.0.1,1433;User ID=sa;Password="' + password.replaceAll('"', '""') +
    '";Encrypt=true;TrustServerCertificate=true;Connect Timeout=5';
  if (mode === 'test') env.SERVICEFLOW_TEST_SQL = connection;
  if (mode === 'api') {
    const database = env.SERVICEFLOW_DEVELOPMENT_DATABASE || 'ServiceFlow';
    if (!/^ServiceFlow(?:_[a-zA-Z0-9_]+)?$/.test(database)) throw new Error('Use a ServiceFlow-prefixed development database name.');
    Object.assign(env, {
      ConnectionStrings__ServiceFlow: connection + ';Database=' + database,
      Jwt__Key: settings.SERVICEFLOW_JWT_KEY,
      Bootstrap__Email: settings.SERVICEFLOW_ADMIN_EMAIL,
      Bootstrap__Password: settings.SERVICEFLOW_ADMIN_PASSWORD,
      Bootstrap__Demo: settings.SERVICEFLOW_DEMO || 'false',
      Bootstrap__DemoPassword: settings.SERVICEFLOW_DEMO_PASSWORD || '',
      Database__Initialize: 'true',
      ASPNETCORE_ENVIRONMENT: 'Development',
      ASPNETCORE_URLS: env.SERVICEFLOW_API_URL || 'http://localhost:5080'
    });
  }
}
const args = mode === 'test' ? ['test', 'ServiceFlow.slnx'] :
  ['run', '--project', 'backend/ServiceFlow.Api', '--no-launch-profile'];
const child = spawn('dotnet', [...args, ...options], { cwd, env, stdio: 'inherit' });
child.on('error', error => { throw error; });
child.on('exit', code => { process.exitCode = code ?? 1; });
