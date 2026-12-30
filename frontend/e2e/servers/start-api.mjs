// Starts the API for the end-to-end tests (D83): its own database (FurnitureStore_E2E, or E2E_SQL), fresh test data
// on every run (--seed), emails written to a folder the tests read, and Nedarim Plus pointed at the fake server.
// Uses the built Debug DLL (dotnet Store.Api.dll), like local development and CI; the newest bin/Debug/net* folder is
// taken, so a move to a new .NET version needs no change here. E2E_API_DLL overrides the path.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, readFileSync, rmSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import settings from '../support/settings.cjs';

const { E2E } = settings;

const here = dirname(fileURLToPath(import.meta.url));
const apiDir = resolve(here, '../../../backend/src/Store.Api');
const dll = resolve(process.env.E2E_API_DLL ?? newestBuild());
if (!existsSync(dll)) {
  console.error(`API not built: ${dll}. Run "dotnet build" in backend first.`);
  process.exit(1);
}

// --seed deletes the catalog, orders, payments, leads and coupons: refuse any database that is not an E2E one.
const database = databaseName(E2E.sql);
if (!database || !/_E2E$/i.test(database)) {
  console.error(`Refusing to seed "${database ?? '(no single database name)'}": the end-to-end database name must end with _E2E.`);
  process.exit(1);
}

rmSync(E2E.emailsDir, { recursive: true, force: true });

const env = {
  ...process.env,
  ConnectionStrings__Default: E2E.sql,
  Store__PublicBaseUrl: E2E.webUrl,
  Store__InitialAdminEmail: E2E.adminEmail,
  Store__NotificationEmail: E2E.storeEmail,
  Store__AllowDemoSeed: 'true',
  Email__PickupFolder: E2E.emailsFolder,
  // The same on every machine, whatever is in the developer's user-secrets: emails to the folder, images on disk.
  Email__Smtp__Host: '',
  Images__Provider: 'Local',
  Nedarim__ApiBaseUrl: E2E.fakeNedarimUrl,
  Nedarim__MosadId: '0',
  Nedarim__ApiValid: 'e2e',
  Nedarim__RequireSignature: 'true',
  Nedarim__WebhookSecrets__0: E2E.webhookSecret,
  Nedarim__ReconcileJobEnabled: 'false',
  Turnstile__SecretKey: '',
  // Every request in the tests comes from one address (the browser and the SSR server), so no limit may block them.
  RateLimiting__GlobalPermitPerMinute: '100000',
  RateLimiting__AuthPermitPerMinute: '1000',
  RateLimiting__SearchPermitPerMinute: '10000',
  RateLimiting__CartPermitPerMinute: '10000',
  RateLimiting__CheckoutPermitPerMinute: '10000',
  RateLimiting__CouponPermitPerMinute: '10000',
  RateLimiting__PaymentCallbackPermitPerMinute: '10000',
  RateLimiting__OrderStatusPermitPerMinute: '10000',
  RateLimiting__LeadsPermitPerMinute: '10000',
};
const args = ['--environment', 'Development'];

const seed = spawnSync('dotnet', [dll, ...args, '--seed'], { cwd: apiDir, env, stdio: 'inherit' });
if (seed.status !== 0) process.exit(seed.status ?? 1);

const api = spawn('dotnet', [dll, ...args, '--urls', E2E.apiUrl], { cwd: apiDir, env, stdio: 'inherit' });
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => api.kill(signal));
api.on('exit', (code) => process.exit(code ?? 0));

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

/** ה-DLL של Build ה-Debug בגרסת ה-.NET של הפרויקט (גם כשעדיין אין Build, כדי שהשגיאה תראה את הנתיב הנכון). */
function newestBuild() {
  return join(apiDir, 'bin/Debug', targetFramework(), 'Store.Api.dll');
}
