# Performance (T-52)

Measured on 2026-12-17 against a separate database (`FurnitureStore_Perf`) filled with the full volume from the plan:
**2,000 products, 10,055 variants, 100,000 orders, 20,000 leads** (`dotnet Store.Api.dll --environment Development --seed-full`).

Machine: laptop, Intel Core i7-1355U (12 threads), 16 GB RAM, SQL Server 2022 Developer, API and database on the same machine.
Each scenario: 3 warm-up calls, then 30 measured calls over HTTP (`measure.py`), one client at a time.

> The laptop is noisy: unchanged scenarios moved by up to ~80% between the two runs (mostly slower in the second run,
> e.g. the product page 18 → 32 ms). Conclusions below rely on the SQL Server numbers (logical reads and CPU from Query
> Store and `STATISTICS IO/TIME`), which are stable, and not on single latency figures.

## Results (latency over HTTP, ms)

| Scenario | p50 before | p95 before | p50 after | p95 after |
|---|---:|---:|---:|---:|
| Category tree (cached) | 12 | 16 | 16 | 29 |
| Category page, default sort + facets | 48 | 69 | 86 | 197 |
| Leaf category, price sort | 39 | 59 | 67 | 75 |
| Category + price range + in stock | 62 | 108 | 89 | 176 |
| Category + attribute filter | 145 | 217 | 160 | 241 |
| Category page 20 (deep paging) | 27 | 43 | 47 | 56 |
| On sale, best selling | 66 | 80 | 73 | 80 |
| Search (full text) | 101 | 128 | 127 | 226 |
| Suggest | 40 | 51 | 47 | 85 |
| Product page | 18 | 31 | 32 | 36 |
| **Admin orders, default (to handle)** | **192** | **262** | **103** | **119** |
| Admin orders, 3 statuses (Paid, Delivered, Cancelled) | 133 | 161 | 125 | 142 |
| Admin orders, date range | 30 | 36 | 31 | 33 |
| Admin orders, search name | 212 | 246 | 222 | 335 |
| Admin orders, search phone | 211 | 321 | 190 | 202 |
| Admin orders, page 100 | 163 | 177 | 185 | 198 |
| Admin products list | 46 | 49 | 45 | 48 |
| Admin products search | 65 | 149 | 63 | 68 |
| Admin dashboard (cached) | 16 | 25 | 16 | 16 |

The catalog scenarios did not change between the runs (no catalog code changed); their differences are machine noise.

## Main operations — execution plans

### 1. Admin order list ("to handle" = Paid, InProduction, ReadyForDelivery, DeliveryScheduled)

EF Core 9 sent a list of values as one JSON parameter (`Status IN (SELECT value FROM OPENJSON(@statuses))`). SQL Server
could not see the values when it compiled the plan, so it guessed a large share of the 100,000 orders, scanned the
`(Status, CreatedAt)` index in parallel and sorted.

| | Logical reads (Orders) | CPU | Elapsed |
|---|---:|---:|---:|
| Before: statuses as an `OPENJSON` parameter | 5,231 | 423 ms | 202 ms |
| After: statuses as constants (`EF.Constant`) | 514 | 62 ms | 55 ms |

Measured by hand with `STATISTICS IO/TIME` in [`status-filter.sql`](status-filter.sql) (plans described here, not saved).

**Change:** `AdminOrderRepository` and `AdminProductRepository` pass the status list with `EF.Constant` (sorted, distinct);
the products change is for consistency (three statuses) and was not measured separately.
**Since .NET 10 (D85):** EF Core 10 no longer uses `OPENJSON` by default; it sends each value as its own parameter, padded to
fixed list sizes (`IN (@p1, @p2, ...)`), so SQL Server sees the values. The measurements above are from EF Core 9 and should be
rerun on staging (T-71); `EF.Constant` still works and may no longer be needed.
There are only a few status combinations, so the plan cache stays small. Other lists (product ids, SKUs, category
scopes) stay parameters on purpose: their values vary a lot, and constants would fill the plan cache.

### 2. Category listing with facets

A category page runs one query for the page, one for the count, one for the price range, one for brands and one per
attribute facet. With 2,000 products each query costs 20–36 ms and 350–5,600 logical reads (Query Store); the slowest
page, a category with an attribute filter, adds one facet query per selected attribute (~145–160 ms in total).
`Products` is only 1.3 MB (2,000 rows), so the reads come from the joins to variants, categories and attribute values,
not from wide rows; SQL Server's missing-index suggestions on `Products` would save little at this size.

**No change now.** If the catalog grows by an order of magnitude, the next steps are, in order:
1. cache the facets of a category without filters (they change only when a product is saved, like the category tree);
2. an index on `ProductVariants (IsAvailable, Stock) INCLUDE (ProductId)` for the "in stock" checks (missing-index DMV suggestion, 19% impact);
3. merge the per-attribute facet queries into one grouped query.

## Known limits (accepted)

- **Admin order search by name or phone** scans the orders (~5,000 reads, ~70 ms in SQL, ~200 ms over HTTP): the
  `FirstName OR LastName` prefix condition together with sorting by date makes SQL Server read the date index backwards.
  At the store's real volume (a few thousand orders a year) this is a few milliseconds; with 100,000 orders it is still
  admin-only and well under a second. If it becomes slow: search names through a single normalized "full name" column.
- **Deep paging** (page 100 of delivered orders, `OFFSET 2475`) costs ~180 ms; admins filter by date instead.
- The dashboard and the category tree are served from the cache (D32, T-10); the numbers above are cache hits.

## How to rerun

```bash
# 1. Build and fill the perf database (about 9 minutes)
cd backend/src/Store.Api && dotnet build
ConnectionStrings__Default="Server=localhost;Database=FurnitureStore_Perf;Trusted_Connection=True;TrustServerCertificate=True" \
Store__AllowDemoSeed=true dotnet bin/Debug/net10.0/Store.Api.dll --environment Development --seed-full

# 2. Run the API against it on port 5199 with the background jobs off and the limits high
ConnectionStrings__Default="Server=localhost;Database=FurnitureStore_Perf;Trusted_Connection=True;TrustServerCertificate=True" \
ASPNETCORE_URLS=http://localhost:5199 Email__OutboxJobEnabled=false Cart__CleanupJobEnabled=false \
Orders__ExpiryJobEnabled=false Admin__ChangeLogCleanupJobEnabled=false RateLimiting__GlobalPermitPerMinute=100000 \
RateLimiting__AuthPermitPerMinute=1000 RateLimiting__SearchPermitPerMinute=100000 \
dotnet bin/Debug/net10.0/Store.Api.dll --environment Development
#    and enable Query Store: ALTER DATABASE FurnitureStore_Perf SET QUERY_STORE = ON (QUERY_CAPTURE_MODE = ALL)

# 3. Measure (writes the tables, the heaviest SQL and SQL Server's missing-index suggestions).
#    The script refuses to run unless the database ends with _Perf and the API is on localhost.
python -I docs/performance/measure.py http://localhost:5199 FurnitureStore_Perf <admin email> out.md
```

The admin login in the script resets the admin password of the perf database and reads the reset link and the sign-in
code from the email outbox table, exactly like the integration tests; with `Email__OutboxJobEnabled=false` nothing is sent.
The "after" table was taken before the "all statuses" row was added to the script.
