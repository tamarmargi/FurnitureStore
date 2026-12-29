# Load test (D84)

A k6 script that simulates visitors: the home page, categories with filters and sorting, product pages, search and
suggestions, the cart, and about 5% who check out and pay. It complements [README.md](README.md) (T-52), which measured
single requests one at a time; here many visitors run at once.

## Files

| File | What it does |
|---|---|
| [`loadtest/store.js`](../../loadtest/store.js) | The k6 script: scenarios, the visitor journey, the pass thresholds |
| [`loadtest/start-api.mjs`](../../loadtest/start-api.mjs) | Starts the API (Release build) on the database `FurnitureStore_Perf` with high rate limits, plus the fake Nedarim Plus from the end-to-end tests. `--seed` recreates the plan's full volume (2,000 products, 100,000 orders, 20,000 leads). Refuses a database whose name does not end with `_Perf` |

## Scenarios

| `SCENARIO` | Visitors at once | Duration | Meaning |
|---|---:|---|---|
| `smoke` | 2 | 30 s | Checks the script before a real run |
| `normal` | 20 | 5 min | An ordinary day |
| `peak` | up to 150 | 1 min ramp-up, 5 min hold, 30 s ramp-down | A big sale or a showroom event |

Each visitor waits 1–3 seconds between pages, like a person reading. About 30% add a product to the cart, and 5%
(`CHECKOUT_RATE`) also create an order, receive a signed payment callback, and check that the order page shows "paid".

**Pass line:** 95% of the browsing responses under 500 ms, under 1% errors, more than 99% of the checks passing; the
checkout and the payment callback under 1.5 s (95%). The `setup()` requests and the fake Nedarim Plus are not counted. A cart answer of 409 or 422 (the item ran out meanwhile) is a correct answer,
not an error.

## How to run

The plan is to run it on the staging server in the cloud (T-71). k6 does not run on the development laptop: Docker
Desktop 4.78 fails to start there because of a bug with a non-English Windows user name (it cannot use the sockets it
creates under the user's folder), and k6 was not installed separately. The checkout flow of the script (order, signed
callback, "paid" status) was checked once against the local API with a short script, without load.

**On a staging machine (Linux), with the fake Nedarim Plus (the full flow including payment).** All commands from the
repository root. First terminal (keeps running):

```bash
(cd backend && dotnet build src/Store.Api -c Release)
node loadtest/start-api.mjs --seed
```

Second terminal (`--network host`, because the API listens only on 127.0.0.1; start with `SCENARIO=smoke`):

```bash
docker run --rm -i --network host -v "$PWD/loadtest:/scripts" -e SCENARIO=peak -e NEDARIM_URL=http://localhost:4498 grafana/k6 run /scripts/store.js
```

Later runs can skip `--seed`; each run starts the fake Nedarim Plus transaction numbers from a new value.
`start-api.mjs` listens only on the machine itself (`PERF_BIND` changes that): it runs with almost no rate limits and a
signing secret that is public in the repository, so never open its port to the internet.

**Against the real staging site (real Nedarim Plus test institution):** leave `NEDARIM_URL` out, so no purchases run and
no transactions are opened in Nedarim Plus, and raise the rate limits on staging for the test only (all virtual visitors
come from one address). Run k6 from a separate machine in the same region, not from the server itself, so k6 does not
take the server's CPU.

## What the concurrency tests found (before the load test)

`backend/tests/Store.Tests/Integration/ConcurrencyTests.cs` (T-61) runs conflicting operations at the same moment:

| Scenario | Result |
|---|---|
| Two customers pay for the last unit at once | Both orders paid, stock 0 (never negative), exactly one gets the unit and the other is flagged "paid without stock" |
| The admin saves new stock while a payment lowers it | No change is lost: either the payment lowers the new stock, or the save gets 409 with the current state |
| The admin cancels an unpaid order while its payment arrives | One consistent state: paid (cancel refused, stock lowered) or cancelled (payment flagged "paid after cancel", stock unchanged) |
| A bulk change of 100 orders while another admin moves one of them | Exactly one of the two wins on the shared order; the other 99 update; one history row per order |
| Ten payments for the same product at once | All ten paid with 200 |

The races run three rounds each, and the payment request is prepared before the race, so both sides leave together.

**Found and fixed:** ten payments for the same product arriving at once. Each payment also updates the product row
(sales count and stock fields), so the payments collided. The callback retried only 3 times with no wait, so one of the
ten answered 503, and Nedarim Plus does not resend a callback: that payment would have waited for the hourly
reconciliation. The callback now retries up to 10 times with a growing random wait (25–250 ms, about 1.35 s at most in
all), which spreads the payments apart; each of the ten succeeds within its attempts in the worst case, so about ten
simultaneous payments for one product is the designed limit. After the request is verified, the payment is processed
even if Nedarim Plus closes the connection meanwhile (only a server shutdown or 30 s stop it).
