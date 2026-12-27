# Cache (T-51)

What the API keeps in memory, for how long, what clears it, and how to move to Redis when there is more than one
server. The plan's table ("Cache" in `docs/work-plan.html`) is fully implemented; this page is the reference for the code.

## What is cached

All caches are `IMemoryCache` behind an interface in `Store.BL/Caching` (registered as singletons in `AddBl()`).
Every key carries a **version number**, and `Invalidate()` raises it: the next read misses and loads from the
database, and the old entries simply expire. Nothing is removed key by key.

| Cache | Keys | Lifetime (`Cache:*`) | Cleared by `Invalidate()` when |
|---|---|---|---|
| `ICatalogCache` | `catalog:v{n}:category-tree` (tree, menu, "החל מ" prices), `catalog:v{n}:weekly-deals`, `catalog:v{n}:sitemap` | `Catalog`, 1 hour | a category is created, edited, moved or deleted; a category's attributes or the attribute library change; a product is saved, published, hidden, deleted or restored (also in bulk); a payment takes stock; a paid order is cancelled or returned and the stock goes back; a content page is saved (sitemap) |
| `IContentCache` | `content:v{n}:site` (store details, active top-bar messages, linked content pages), `content:v{n}:banners`, `content:v{n}:page:{slug}` | `Content`, 1 hour | anything is saved in the admin content screens: store details, top bar, a banner (create, edit including its order, delete) or a content page |
| `IDashboardCache` | `dashboard:v{n}` (the admin dashboard numbers) | `Dashboard`, 60 seconds | a payment is recorded or flagged; an order changes status or is refunded; a lead arrives or changes; a product's stock or status changes |

The banners entry keeps every active banner that has not ended; start and end dates are checked on each request, so a
scheduled banner appears and disappears on time inside the hour.

The lifetimes can be changed in `appsettings` without a deployment of code:

```json
"Cache": { "Catalog": "01:00:00", "Content": "01:00:00", "Dashboard": "00:01:00" }
```

## What is never cached

Filter and search results (too many combinations, and some depend on stock), carts, prices at checkout, orders,
the order status page and anything in the admin lists. These are always read from the database.

## Tests

- `tests/Store.Tests/Caching`: one load per key, a new load after `Invalidate()`, expiry after the lifetime, and no
  caching of a missing value (`MemoryCatalogCacheTests`, `MemoryContentCacheTests`, `MemoryDashboardCacheTests`).
- Integration tests check that a save shows on the public API at once (for example `ContentApiTests`: a saved page,
  an emptied page, store details and the top bar).

## Moving to Redis (more than one API server)

With one server, `IMemoryCache` is enough. With two or more servers behind a load balancer, each server has its own
memory and its own version numbers, so a save on one server would not clear the cache on the others, and visitors
could see old prices or old content for up to an hour. That is the time to move.

### The plan

1. **Redis:** add Amazon ElastiCache for Redis (or Valkey) in the same VPC as the API servers, with TLS and an auth
   token from Secrets Manager (`ConnectionStrings__Redis`).
2. **Implementations:** add `RedisCatalogCache`, `RedisContentCache` and `RedisDashboardCache` next to the memory ones,
   implementing the **same interfaces**. No service changes, because the services only know `ICatalogCache`,
   `IContentCache` and `IDashboardCache`.
3. **Shared version number:** keep the version in Redis itself, one key per cache (`ver:catalog`, `ver:content`,
   `ver:dashboard`).
   - `Invalidate()` runs `INCR ver:catalog`. Every server sees the new number on its next read.
   - A read first gets the version (`GET ver:catalog`), then the data key `catalog:v{n}:category-tree`.
   - `IDistributedCache` has no atomic increment, so use `StackExchange.Redis` (`IConnectionMultiplexer`) directly
     for the version, and `IDistributedCache` (or the same connection) for the values.
4. **Values:** serialize with `System.Text.Json` and set the same lifetimes as today (`AbsoluteExpirationRelativeToNow`).
5. **Registration:** choose by settings in `AddBl()`. When `ConnectionStrings:Redis` is set, register the Redis classes;
   otherwise keep the memory ones. Local development stays without Redis.
6. **Failure:** if Redis cannot be reached, load from the database and log a warning (ids only, no personal data).
   A cache outage must never take the site down.
7. **Tests:** run the cache tests against a Redis container (Testcontainers), like SQL Server today, and add a test
   with two cache instances: an `Invalidate()` on one is seen by the other.

### Alternative: HybridCache

.NET 9+ has `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`), which keeps a short copy in each server's memory and
the shared copy in Redis, and protects against many servers loading the same key at once. It can replace step 3 with
tags (`RemoveByTagAsync("catalog")`). Before choosing it, check how the version in use removes the in-memory copies
on the *other* servers. Until that is confirmed, keep the in-memory lifetime short (for example 30 seconds) so they
agree within that time.

### What does not change

The keys, the lifetimes, the list of events that call `Invalidate()`, and the rule that filters, carts and checkout are
never cached.
