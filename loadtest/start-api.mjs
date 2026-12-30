// Starts the API for the load test (T-61 load, D84) on its own database (FurnitureStore_Perf, or PERF_SQL) with the
// plan's full volume, plus the fake Nedarim Plus from the end-to-end tests, so checkouts open a payment window and get
// a signed callback without touching the real Nedarim Plus.
// Usage: node loadtest/start-api.mjs [--seed]   (--seed recreates the full data: 2,000 products, 100,000 orders)
// Uses the Release build (dotnet build src/Store.Api -c Release), which is closer to production than Debug.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const apiDir = resolve(here, '../backend/src/Store.Api');
const sql = process.env.PERF_SQL ?? 'Server=localhost;Database=FurnitureStore_Perf;Trusted_Connection=True;TrustServerCertificate=True';
const apiPort = process.env.PERF_API_PORT ?? '5481';
const nedarimPort = process.env.PERF_NEDARIM_PORT ?? '4498';
// The same test secret as the integration tests; the load script signs its callbacks with it.
const webhookSecret = 'whsec_0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef';

// The API listens only on this machine unless PERF_BIND says otherwise: it runs with almost no rate limits and with a
// signing secret that is public in the repository. For k6 in Docker on Linux use --network host instead of opening it.
const bind = process.env.PERF_BIND ?? '127.0.0.1';

// --seed deletes and recreates all the data: refuse any database that is not a performance one.
const database = databaseName(sql);
if (!database || !/_Perf$/i.test(database)) {
  console.error(`Refusing to run on "${database ?? '(no single database name)'}": the load-test database name must end with _Perf.`);
  process.exit(1);
}

const dll = newestBuild();
if (!dll) {
  console.error('API not built in Release. Run "dotnet build src/Store.Api -c Release" in backend first.');
  process.exit(1);
}

const env = {
  ...process.env,
  ConnectionStrings__Default: sql,
  Store__AllowDemoSeed: 'true',
  // Only warnings: a log line per request would measure the console, not the API.
  Serilog__MinimumLevel__Default: 'Warning',
  Email__PickupFolder: join(tmpdir(), 'furniturestore-load-emails'),
  Email__Smtp__Host: '',
  Images__Provider: 'Local',
  Nedarim__ApiBaseUrl: `http://localhost:${nedarimPort}`,
  Nedarim__MosadId: '0',
  Nedarim__ApiValid: 'load',
  Nedarim__RequireSignature: 'true',
  Nedarim__WebhookSecrets__0: webhookSecret,
  Nedarim__ReconcileJobEnabled: 'false',
  Turnstile__SecretKey: '',
  // Every virtual visitor comes from the same address, so the per-address limits must not block them.
  RateLimiting__GlobalPermitPerMinute: '1000000',
  RateLimiting__AuthPermitPerMinute: '100000',
  RateLimiting__SearchPermitPerMinute: '1000000',
  RateLimiting__CartPermitPerMinute: '1000000',
  RateLimiting__CheckoutPermitPerMinute: '1000000',
  RateLimiting__CouponPermitPerMinute: '1000000',
  RateLimiting__PaymentCallbackPermitPerMinute: '1000000',
  RateLimiting__OrderStatusPermitPerMinute: '1000000',
  RateLimiting__LeadsPermitPerMinute: '1000000',
};
const args = ['--environment', 'Development'];

if (process.argv.includes('--seed')) {
  const seed = spawnSync('dotnet', [dll, ...args, '--seed-full'], { cwd: apiDir, env, stdio: 'inherit' });
  if (seed.status !== 0) process.exit(seed.status ?? 1);
}

// Transaction ids are unique in the database, which is kept between runs: each run starts from a new number.
const nedarim = spawn('node', [resolve(here, '../frontend/e2e/servers/fake-nedarim.mjs')], {
  env: { ...process.env, FAKE_NEDARIM_PORT: nedarimPort, FAKE_NEDARIM_START: String(Math.floor(Date.now() / 1000)) },
  stdio: 'inherit',
});
const api = spawn('dotnet', [dll, ...args, '--urls', `http://${bind}:${apiPort}`], { cwd: apiDir, env, stdio: 'inherit' });
for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => {
    api.kill(signal);
    nedarim.kill(signal);
  });
}
api.on('exit', (code) => {
  nedarim.kill();
  process.exit(code ?? 0);
});

/**
 * שם המסד מה-Connection String, או null כשהוא חסר, מופיע יותר מפעם אחת (SqlClient לוקח את האחרון), או כשמצורף קובץ
 * מסד (AttachDbFilename), כדי שאי אפשר יהיה לעקוף את הבדיקה ולמחוק מסד אחר.
 */
function databaseName(connectionString) {
  const pairs = connectionString.split(';').map((part) => part.split('=')).filter((kv) => kv.length >= 2);
  const key = (kv) => kv[0].trim().toLowerCase().replace(/\s+/g, ' ');
  if (pairs.some((kv) => key(kv) === 'attachdbfilename')) return null;
  const names = pairs.filter((kv) => ['database', 'initial catalog'].includes(key(kv)));
  return names.length === 1 ? names[0].slice(1).join('=').trim() : null;
}

/** ה-TargetFramework מ-backend/Directory.Build.props (למשל net10.0), כדי לא להריץ Build ישן של גרסה קודמת. */
function targetFramework() {
  const props = readFileSync(resolve(apiDir, '../../Directory.Build.props'), 'utf8');
  const match = /<TargetFramework>\s*(net[\d.]+)\s*<\/TargetFramework>/.exec(props);
  if (!match) throw new Error('TargetFramework not found in backend/Directory.Build.props');
  return match[1];
}

/** ה-DLL של Build ה-Release בגרסת ה-.NET של הפרויקט, או null כשעדיין אין Build כזה. */
function newestBuild() {
  const path = join(apiDir, 'bin/Release', targetFramework(), 'Store.Api.dll');
  return existsSync(path) ? path : null;
}
