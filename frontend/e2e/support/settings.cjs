// The end-to-end test settings, shared by the servers (start-api.mjs) and the tests (D83). Test values only: the
// webhook secret signs fake Nedarim Plus callbacks against the test database. CommonJS, so that both the ES-module
// servers and the TypeScript tests (which Playwright compiles to CommonJS) can load it.
const { resolve } = require('node:path');

const E2E = {
  webUrl: 'http://localhost:4300',
  apiUrl: 'http://localhost:5381',
  fakeNedarimUrl: 'http://localhost:4398',
  sql: process.env.E2E_SQL ?? 'Server=localhost;Database=FurnitureStore_E2E;Trusted_Connection=True;TrustServerCertificate=True',
  adminEmail: 'admin@e2e.test',
  storeEmail: 'store@e2e.test',
  webhookSecret: 'whsec_' + 'e2e0'.repeat(16),
  /** Relative to the API project (Email:PickupFolder). */
  emailsFolder: 'App_Data/e2e-emails',
  emailsDir: resolve(__dirname, '../../../backend/src/Store.Api/App_Data/e2e-emails'),
};

module.exports = { E2E };
