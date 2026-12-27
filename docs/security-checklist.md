# Security checklist (T-54, D43)

Run through this list before every deployment to Staging or Production. Each item says where it is enforced.

## Secrets
- [ ] No secret is in Git: `appsettings*.json` hold only empty placeholders (checked by `SecurityTests.Settings_ContainNoSecrets`).
- [ ] Production secrets come from environment variables or AWS Secrets Manager (T-71):
  `ConnectionStrings__Default`, `Turnstile__SecretKey`, Nedarim Plus credentials, email provider key.
  AWS access for S3 comes from the instance IAM role, never from a key in settings.
- [ ] Local development uses `dotnet user-secrets` or `appsettings.*.local.json` (ignored by Git).
- [ ] `Turnstile:SecretKey` is set (startup logs a warning when it is empty outside Development).
- [ ] The first admin has set a password through "forgot password" (D21); no password exists in code or settings.

## HTTP
- [ ] HTTPS only: HSTS (1 year) outside Development; the auth cookie is `Secure`, `HttpOnly`, `SameSite=Strict`.
- [ ] Every API response has `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`,
  `Content-Security-Policy: default-src 'none'`, `Permissions-Policy`; no `Server` header (`SecurityTests`).
- [ ] The Angular SSR site sends its own CSP with a new nonce per page (`frontend/src/csp.ts`, D79): set
  `NODE_ENV=production` on the site's server (startup warns when `SITE_URL` is set and the CSP is off), and add any new
  outside origin to the policy — scripts and frames, and also `connect-src` if the API moves to another domain.
  Rendered pages are sent `Cache-Control: private, no-store`, so the CDN must not cache them (each has its own nonce).
- [ ] Behind a proxy or load balancer, `ReverseProxy:KnownNetworks` lists only its networks, so `X-Forwarded-For`
  cannot be forged by clients (otherwise rate limits and Turnstile see the proxy's address), and
  `ReverseProxy:ForwardLimit` equals the number of proxies (CloudFront + load balancer = 2, with CloudFront's ranges listed).
- [ ] The proxy allows request bodies of ~210 MB only on `/api/admin/images` (D40).

## Abuse
- [ ] Rate limits per client (IPv4 address or IPv6 /64 network): global 300/min, login/register/reset 10/min,
  coupon 10/min, checkout 10/min, leads 5/min, search 120/min, cart 60/min, order status 60/min, payment callback 120/min.
- [ ] Turnstile on registration and leads; on login from the 4th attempt per email in 15 minutes (registered or not); Cloudflare outages never block customers.
- [ ] The global limit excludes the payment callback, health and `/media` (served by the CDN in production).
- [ ] Accounts lock for 15 minutes after 5 failures; admins sign in with an emailed code (D21) and can be unlocked by another admin (D42).

## Logs
- [ ] No phone, email, address, payment data, order token or search text in logs: `SanitizingSink` redacts emails and long
  numbers, drops the raw request path, and request lines show only the route template (`SecurityTests`, `LogSanitizerTests`).
- [ ] Log only ids (order number, user id, product id) in new code.

## Data
- [ ] Prices, discounts and delivery are computed on the server; only the verified Nedarim Plus callback marks an order paid.
- [ ] Uploaded images are checked by content, re-encoded without metadata, and stored under random names (D40).
- [ ] Daily database backups kept 30 days (T-71).
