"""
Performance measurement for T-52: runs the main API scenarios against a running Store.Api (perf database),
prints p50/p95/max latency per scenario, and then the heaviest SQL statements from Query Store.

Usage: python -I measure.py http://localhost:5199 FurnitureStore_Perf admin@email out.md
Only the Python standard library and the sqlcmd tool are used. It resets the admin password, so it refuses to run
against anything but a *_Perf database on localhost.
"""
import http.cookiejar
import json
import math
import statistics
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE, DB, ADMIN_EMAIL, OUT = sys.argv[1:5]
if not DB.endswith("_Perf") or urllib.parse.urlparse(BASE).hostname not in ("localhost", "127.0.0.1"):
    sys.exit("measure.py runs only against a *_Perf database and an API on localhost (it resets the admin password).")
RUNS = 30
WARMUP = 3


def sql(query):
    """Runs a query with sqlcmd against the perf database and returns the raw text."""
    out = subprocess.run(["sqlcmd", "-S", "localhost", "-E", "-d", DB, "-b", "-y", "0", "-Q",
                          "SET NOCOUNT ON; " + query], capture_output=True, text=True, encoding="utf-8")
    if out.returncode != 0:
        sys.exit(f"sqlcmd failed: {out.stdout.strip()} {out.stderr.strip()}")
    return out.stdout.strip()


def client():
    jar = http.cookiejar.CookieJar()
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))


def call(opener, method, path, body=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method,
                                 headers={"Content-Type": "application/json"} if data else {})
    with opener.open(req, timeout=60) as resp:
        payload = resp.read()
        return json.loads(payload) if payload else None


def latest_email(template):
    email = ADMIN_EMAIL.replace("'", "''")
    raw = sql(f"SELECT TOP 1 PayloadJson FROM EmailOutbox WHERE [To] = N'{email}' AND Template = N'{template}' "
              "ORDER BY Id DESC")
    if not raw:
        sys.exit(f"No {template} email for the admin in the outbox (is the outbox job off?).")
    return json.loads(raw)


def admin_client():
    """Signs the admin in exactly like the integration tests: reset link, password, then the emailed code."""
    opener = client()
    call(opener, "POST", "/api/account/forgot-password", {"email": ADMIN_EMAIL})
    url = urllib.parse.urlparse(latest_email("PasswordReset")["url"])
    q = urllib.parse.parse_qs(url.query)
    call(opener, "POST", "/api/account/reset-password",
         {"userId": int(q["uid"][0]), "token": q["token"][0], "newPassword": "PerfAdmin1"})
    call(opener, "POST", "/api/account/login", {"email": ADMIN_EMAIL, "password": "PerfAdmin1", "rememberMe": False})
    code = latest_email("TwoFactorCode")["code"]
    call(opener, "POST", "/api/account/login/two-factor", {"code": code, "rememberMe": False})
    return opener


def measure(opener, name, path, results):
    for _ in range(WARMUP):
        call(opener, "GET", path)
    times = []
    for _ in range(RUNS):
        start = time.perf_counter()
        call(opener, "GET", path)
        times.append((time.perf_counter() - start) * 1000)
    times.sort()
    p95 = times[math.ceil(len(times) * 0.95) - 1]
    results.append((name, path, statistics.median(times), p95, times[-1]))
    print(f"{name:<45} p50 {statistics.median(times):7.1f}  p95 {p95:7.1f}  max {times[-1]:7.1f} ms", flush=True)


def main():
    guest = client()
    tree = call(guest, "GET", "/api/categories/tree")
    leaf = tree[0]
    while leaf.get("children"):
        leaf = leaf["children"][0]
    root_slug = tree[0]["slug"]
    listing = call(guest, "GET", f"/api/products?category={urllib.parse.quote(root_slug)}&pageSize=16")
    product = listing["items"][0]["slug"]
    facets = listing.get("facets") or []
    attr = next((f"{f['code']}:{f['values'][0]['value']}" for f in facets if f.get("values")), None)
    word = listing["items"][0]["name"].split()[0]

    sql("ALTER DATABASE CURRENT SET QUERY_STORE CLEAR")
    results = []
    scenarios = [
        ("Category tree (cached)", "/api/categories/tree"),
        ("Category page, default sort + facets", f"/api/products?category={urllib.parse.quote(root_slug)}&pageSize=16"),
        ("Leaf category, price sort", f"/api/products?category={urllib.parse.quote(leaf['path'])}&sort=price&dir=asc&pageSize=16"),
        ("Category + price range + in stock",
         f"/api/products?category={urllib.parse.quote(root_slug)}&priceMin=1000&priceMax=6000&inStock=true&pageSize=16"),
        ("Category page 20 (deep paging)", f"/api/products?category={urllib.parse.quote(root_slug)}&page=20&pageSize=16"),
        ("On sale, best selling", "/api/products?onSale=true&sort=bestSelling&pageSize=16"),
        ("Search (full text)", f"/api/products?q={urllib.parse.quote(word)}&pageSize=16"),
        ("Suggest", f"/api/products/suggest?q={urllib.parse.quote(word[:3])}"),
        ("Product page", f"/api/products/{urllib.parse.quote(product)}"),
    ]
    if attr:
        scenarios.insert(4, ("Category + attribute filter", f"/api/products?category={urllib.parse.quote(root_slug)}&attr={urllib.parse.quote(attr)}&pageSize=16"))
    for name, path in scenarios:
        measure(guest, name, path, results)

    admin = admin_client()
    for name, path in [
        ("Admin orders, default (to handle)", "/api/admin/orders"),
        ("Admin orders, all statuses", "/api/admin/orders?status=all&pageSize=25"),
        ("Admin orders, 3 statuses", "/api/admin/orders?status=Paid&status=Delivered&status=Cancelled&pageSize=25"),
        ("Admin orders, date range", "/api/admin/orders?from=2026-01-01&to=2026-06-30&pageSize=25"),
        ("Admin orders, search name", "/api/admin/orders?q=%D7%9B%D7%94%D7%9F&pageSize=25"),
        ("Admin orders, search phone", "/api/admin/orders?q=0501&pageSize=25"),
        ("Admin orders, page 100", "/api/admin/orders?status=Delivered&page=100&pageSize=25"),
        ("Admin products list", "/api/admin/products?pageSize=25"),
        ("Admin products search", f"/api/admin/products?q={urllib.parse.quote(word)}&pageSize=25"),
        ("Admin dashboard (cached)", "/api/admin/dashboard"),
    ]:
        try:
            measure(admin, name, path, results)
        except urllib.error.HTTPError as e:
            print(f"{name}: HTTP {e.code}")

    top = sql("""
        SELECT TOP 15 CAST(SUM(rs.avg_duration * rs.count_executions) / SUM(rs.count_executions) / 1000.0 AS decimal(10,2)) AS avg_ms,
               CAST(SUM(rs.avg_logical_io_reads * rs.count_executions) / SUM(rs.count_executions) AS bigint) AS avg_reads,
               SUM(rs.count_executions) AS execs,
               REPLACE(REPLACE(LEFT(qt.query_sql_text, 160), CHAR(10), ' '), CHAR(13), ' ') AS query
        FROM sys.query_store_runtime_stats rs
        JOIN sys.query_store_plan p ON p.plan_id = rs.plan_id
        JOIN sys.query_store_query q ON q.query_id = p.query_id
        JOIN sys.query_store_query_text qt ON qt.query_text_id = q.query_text_id
        WHERE qt.query_sql_text NOT LIKE '%query_store%'
        GROUP BY qt.query_sql_text
        ORDER BY avg_ms DESC""")
    missing = sql("""
        SELECT TOP 10 CAST(s.avg_user_impact AS int), s.user_seeks, d.statement, d.equality_columns, d.inequality_columns, d.included_columns
        FROM sys.dm_db_missing_index_group_stats s
        JOIN sys.dm_db_missing_index_groups g ON g.index_group_handle = s.group_handle
        JOIN sys.dm_db_missing_index_details d ON d.index_handle = g.index_handle
        WHERE d.database_id = DB_ID()
        ORDER BY s.avg_user_impact * s.user_seeks DESC""")

    with open(OUT, "w", encoding="utf-8") as f:
        f.write("| Scenario | p50 ms | p95 ms | max ms |\n|---|---:|---:|---:|\n")
        for name, _, p50, p95, mx in results:
            f.write(f"| {name} | {p50:.1f} | {p95:.1f} | {mx:.1f} |\n")
        f.write("\n### Heaviest SQL (Query Store, avg ms / avg logical reads / executions)\n\n```\n" + top + "\n```\n")
        f.write("\n### Missing index suggestions (impact %, seeks, table, equality, inequality, include)\n\n```\n" + missing + "\n```\n")
    print("written", OUT)


main()
