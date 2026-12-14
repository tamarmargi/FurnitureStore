# Decisions

| # | Decision | Why | Alternatives considered |
|---|---|---|---|
| D1 | Angular + ASP.NET Core instead of WordPress/WooCommerce | Developer's main stack; full control over the admin panel and the Nedarim Plus integration | WordPress + WooCommerce (faster start, less control); Next.js + headless commerce |
| D2 | **SQL Server Express** | Known to the developer, first-class EF Core support, `rowversion` for concurrency, no license cost; 10 GB per database is enough because images live in S3 | PostgreSQL (cheaper managed hosting, better fuzzy search; learning curve); SQL Server Web/Standard (only if Express limits are reached — no code change) |
| D3 | Six database-portability rules (see CLAUDE.md) | Keeps a future move to PostgreSQL at ~2.5–4.5 days | None |
| D4 | Angular SSR | SEO for product and category pages (F36) and a fast first load on mobile | Prerender only (stale prices/stock) |
| D5 | Bulk updates: partial success | Admin actions are independent; one conflict should not block 99 valid updates | All-or-nothing |
| D6 | Dynamic category attributes in tables, not JSON | Filtering and facet counts must be indexed and fast in SQL Server | JSON column per product (simple, slow to filter) |
| D7 | Background work in .NET (`BackgroundService` + email outbox table) | One process to run; jobs live in Git and are tested; Express has no SQL Agent | SQL Agent jobs; RabbitMQ |
| D8 | No microservices / RabbitMQ / Redis / BFF / load balancer at launch | Single developer, single store; adds servers and failure points without measurable gain | Add when measurements show a need (cache interfaces allow Redis later) |
| D9 | Payment: Nedarim Plus iframe + server callback | No PCI scope; only the callback marks an order paid | — |
| D10 | Communication: email only (order confirmation, password reset); delivery coordinated by phone | Store owner's request | WhatsApp, SMS, status-change emails (removed) |
| D11 | Store owner's answers (Dec 2026): fixed delivery price per product; up to 12 installments on every order; permanent sales; upholstered bed = one product with storage-box and frame options, mattress sold separately; colour chosen from a material image; showroom visits without appointment | Owner's decisions | Delivery zones by city; time-limited sales with countdown; visit booking form |
| D12 | .NET 9 SDK (as installed) for development | Developer's choice (Dec 2026); starts now without a new install | .NET 10 LTS — **upgrade before launch**, .NET 9 is out of support |
| D13 | Local development on the installed SQL Server (MSSQLSERVER, with Full-Text); docker-compose only for deployment | Already installed with Full-Text; the official Linux image has no Full-Text | SQL Server in Docker (needs a custom image for Full-Text). Integration tests (Testcontainers) still need Docker Desktop running |
| D14 | Payment callback hardening: the server verifies every callback against Nedarim Plus before marking Paid; a late callback (order already cancelled), a second payment for the same order, or stock that ran out at callback time is saved and flagged for the admin instead of being dropped | Param2 is visible in the browser, so the callback alone can be forged; money must never be lost silently | Trust the callback payload (forgeable without a signature or IP list) |
| D15 | Public order pages use a random `PublicToken` (GUID), not the running order number | Running numbers can be guessed and would expose other customers' orders | Order number + cookie check |
| D16 | Price filter and sort use the effective price (`SalePrice` when set, otherwise `Price`), stored as `Products.EffectiveMinPrice` | A product on sale must sort and filter by what the customer pays | Filter by list price (wrong results on sale items) |
| D17 | Two kinds of product options: a **variant attribute** (own SKU, stock and price, e.g. size, main colour) and a **price option** (adds a price delta, no SKU or stock, e.g. handles, legs, second colour) | All combinations as variants explode (thousands of SKUs for a holy-books cabinet) and are impossible to manage | Every option as a variant |
| D18 | Commit and push at the end of every task (T-xx) | Small, clear history | One commit per phase |
