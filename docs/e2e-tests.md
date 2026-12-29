# End-to-end tests (T-62)

Playwright tests that drive the real site in a browser: the Angular site (`ng serve`), the API, and a separate test
database, with a fake Nedarim Plus (D83). They run on every push in GitHub Actions (job `e2e`) and locally with one
command.

## Run locally

1. Build the API once after a change on the server: `cd backend && dotnet build src/Store.Api`.
2. Run: `cd frontend && npm run e2e` (about two minutes). The servers start and stop by themselves:
   - the fake Nedarim Plus on port 4398 (`e2e/servers/fake-nedarim.mjs`);
   - the API on port 5381 (`e2e/servers/start-api.mjs`), on the database `FurnitureStore_E2E` with fresh test data
     (`--seed`) on every run. Set `E2E_SQL` for another server. Your development database is never touched;
   - the site on port 4300, with `/api` sent to port 5381.
3. A failed test keeps a screenshot and a trace in `frontend/test-results`
   (`npx playwright show-trace <trace.zip>`). On GitHub they are attached to the run as `playwright-report`.

Ports 4300, 5381 and 4398 must be free. The usual development servers (4200 and 5281) can keep running.

## What is covered

| File | Journey |
|---|---|
| `e2e/customer.e2e.ts` | Menu, category with a filter, search; a question about a product; a full purchase: cart, checkout, the payment window, the server confirmation, the "thank you" page, the confirmation and store emails, and the emptied cart |
| `e2e/admin.e2e.ts` | Sign-in with the one-time code from the email; dashboard; a paid order found and moved to production; a draft product added and deleted, and the change log |

### How the payment is simulated

The real Nedarim Plus window cannot work on localhost, so:

- The API opens the transaction against the fake server (`Nedarim:ApiBaseUrl`), exactly as against Nedarim Plus.
- The browser loads a fake window from the same address (`page.route` on `https://www.matara.pro/nedarimplus/iframe/v3/`),
  so its messages (`Ready`, `Height`, `TransactionResponse`) come from the real origin and the site handles them as in
  production.
- The test sends the callback that Nedarim Plus would send: JSON signed with HMAC-SHA256 with the test secret, with the
  amount and the token the site sent when it opened the transaction.

Emails are read from `backend/src/Store.Api/App_Data/e2e-emails` (the sign-in code, the password reset link, the order
confirmation).

## The real payment window (manual, on the staging server in the cloud)

Once the site runs on a real address with the test institution (`Nedarim:MosadId=0`, `ApiValid=j+iyEFN3bE`,
`RequireSignature=false`, `CallbackMailError` set), check the real window by hand before switching to the store's
institution:

1. Buy a product. The window shows the amount, the installments selector (up to 12) and the button "תשלום".
2. Pay with a Nedarim Plus test card: `4557440411874990`, expiry `05/31`, CVV `229`, ID `890108558` (works only in
   institution 0; the full list is in the Nedarim Plus docs, "כרטיסי טסט לבדיקות").
3. Expected: the "thank you" page, the order paid in the admin, the confirmation email, and in the payment row the
   approval number and the installments chosen.
4. Try a declined attempt (a wrong CVV): the window shows the error and lets you try again; nothing is recorded.
5. Compare the transaction id in the callback (`PaymentTransactions.ProviderTransactionId`) with the id in the
   Nedarim Plus history, for a card and (if connected) Bit, to confirm the reconciliation matches (D82).
