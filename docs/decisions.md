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
