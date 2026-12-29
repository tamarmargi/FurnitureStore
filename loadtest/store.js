// Load test of the store (k6, D84): visitors browse the home page, categories with filters and sorting, product pages
// and search, add to the cart, and about 5% check out and pay (a signed callback, as Nedarim Plus sends it).
//
//   SCENARIO=normal  20 visitors at once for 5 minutes (an ordinary day).
//   SCENARIO=peak    up to 150 visitors at once for 5 minutes (a big sale or a showroom event).
//   SCENARIO=smoke   2 visitors for 30 seconds, to check the script.
//
// BASE_URL = the API (default http://localhost:5481). NEDARIM_URL = the fake Nedarim Plus that the API uses (started by
// start-api.mjs on port 4498); the script reads from it the token the API sent with the transaction, and signs the
// callback with WEBHOOK_SECRET. Purchases run only when NEDARIM_URL is set (CHECKOUT_RATE, default 0.05); against a
// site that uses the real Nedarim Plus, leave NEDARIM_URL out, so no real transactions are opened.
import http from 'k6/http';
import crypto from 'k6/crypto';
import { check, group, sleep } from 'k6';
import { Counter, Trend } from 'k6/metrics';

const BASE = __ENV.BASE_URL || 'http://localhost:5481';
const NEDARIM = __ENV.NEDARIM_URL;
const SECRET = __ENV.WEBHOOK_SECRET || 'whsec_0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef';
const CHECKOUT_RATE = NEDARIM ? Number(__ENV.CHECKOUT_RATE ?? 0.05) : 0;
const SCENARIO = __ENV.SCENARIO || 'smoke';

const scenarios = {
  smoke: { executor: 'constant-vus', vus: 2, duration: '30s' },
  normal: { executor: 'constant-vus', vus: 20, duration: '5m' },
  peak: {
    executor: 'ramping-vus',
    startVUs: 0,
    stages: [
      { duration: '1m', target: 150 },
      { duration: '5m', target: 150 },
      { duration: '30s', target: 0 },
    ],
  },
};

export const options = {
  scenarios: { visitors: scenarios[SCENARIO] },
  // The pass line (D84): 95% of the browsing responses under half a second, the purchase under 1.5 s, and under 1%
  // errors. Only the visitors' requests count (kind tag), not setup() or the fake Nedarim Plus.
  thresholds: {
    'http_req_failed{kind:browse}': ['rate<0.01'],
    'http_req_failed{kind:checkout}': ['rate<0.01'],
    'http_req_duration{kind:browse}': ['p(95)<500'],
    'http_req_duration{kind:checkout}': ['p(95)<1500'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

const ordersPaid = new Counter('orders_paid');
const paymentTime = new Trend('payment_to_paid_ms', true);
const SEARCH_WORDS = ['ספה', 'מיטה', 'ארון', 'שולחן', 'מזרן', 'כורסה', 'כיסא', 'שידה', 'קומודה', 'ספריה'];
// The cart answers 409 or 422 when a variant ran out or a choice is missing: a correct answer, not a failure.
const cartStatuses = http.expectedStatuses({ min: 200, max: 299 }, 409, 422);

/** מחזיר איבר אקראי מהרשימה. */
const pick = (list) => list[Math.floor(Math.random() * list.length)];

/** התגיות של בקשה: העמוד, וסוג (גלישה או קנייה) שהספים נמדדים לפיו. */
const tagsOf = (page, extra) => ({ page, kind: page === 'checkout' ? 'checkout' : 'browse', ...(extra || {}) });

/** GET עם תגית עמוד, כדי שהדוח יפרט זמנים לכל סוג עמוד. */
function get(path, page, params = {}) {
  return http.get(BASE + path, { ...params, tags: tagsOf(page, params.tags) });
}

/** POST של JSON עם תגית עמוד. */
function post(path, body, page, params = {}) {
  return http.post(BASE + path, JSON.stringify(body), {
    ...params,
    headers: { 'Content-Type': 'application/json' },
    tags: tagsOf(page, params.tags),
  });
}

/**
 * פעם אחת לפני הריצה: נתיבי הקטגוריות מהעץ, ומאגר מוצרים לקנייה (בלי אפשרויות מחיר, עם וריאציה זמינה) מכמה
 * קטגוריות. כך כל מבקר מקבל נתונים אמיתיים מהמסד, בלי מזהים קבועים בסקריפט.
 */
export function setup() {
  const tree = http.get(`${BASE}/api/categories/tree`).json();
  const paths = [];
  const walk = (nodes) => nodes.forEach((n) => { paths.push(n.path); walk(n.children || []); });
  walk(tree);

  const slugs = [];
  for (const path of paths.slice(0, 40)) {
    const list = http.get(`${BASE}/api/products?category=${encodeURIComponent(path)}&pageSize=48`).json();
    (list.items || []).forEach((p) => slugs.push(p.slug));
  }

  const buyable = [];
  for (const slug of slugs.slice(0, 300)) {
    const product = http.get(`${BASE}/api/products/${slug}`).json();
    if (product.isPriceOnRequest || (product.priceOptions || []).length > 0) continue;
    const variant = (product.variants || []).find((v) => v.isAvailable);
    if (variant) buyable.push(variant.id);
  }

  if (paths.length === 0 || slugs.length === 0 || buyable.length === 0) {
    throw new Error(`No data to test with: ${paths.length} categories, ${slugs.length} products, ${buyable.length} buyable.`);
  }

  return { paths, slugs, buyable };
}

/** מבקר אחד: דף הבית, קטגוריה, מוצר, לפעמים חיפוש, לפעמים סל, ולפעמים קנייה ותשלום. */
export default function (data) {
  group('home', () => {
    get('/api/site', 'home');
    get('/api/categories/tree', 'home');
    get('/api/banners', 'home');
    get('/api/home/deals', 'home');
  });
  sleep(1 + Math.random() * 2);

  group('category', () => {
    const sort = pick(['', '&sort=price', '&sort=bestSelling', '&sort=newest', '&sort=price&dir=desc']);
    const filter = pick(['', '', '&inStock=true', '&onSale=true', '&priceMin=1000&priceMax=5000']);
    const page = pick([1, 1, 1, 2, 3]);
    const res = get(`/api/products?category=${encodeURIComponent(pick(data.paths))}${sort}${filter}&page=${page}`, 'category',
      { tags: { name: 'category list' } });
    check(res, { 'category 200': (r) => r.status === 200 });
  });
  sleep(1 + Math.random() * 2);

  group('product', () => {
    const res = get(`/api/products/${pick(data.slugs)}`, 'product', { tags: { name: 'product page' } });
    check(res, { 'product 200': (r) => r.status === 200 });
  });
  sleep(1 + Math.random() * 3);

  if (Math.random() < 0.4) {
    group('search', () => {
      const word = pick(SEARCH_WORDS);
      get(`/api/products/suggest?q=${encodeURIComponent(word.slice(0, 2))}`, 'suggest', { tags: { name: 'suggest' } });
      const res = get(`/api/products?q=${encodeURIComponent(word)}`, 'search', { tags: { name: 'search' } });
      check(res, { 'search 200': (r) => r.status === 200 });
    });
    sleep(1 + Math.random() * 2);
  }

  const buys = Math.random() < CHECKOUT_RATE;
  if (buys || Math.random() < 0.3) {
    group('cart', () => {
      const res = post('/api/cart/items', { variantId: pick(data.buyable), quantity: 1 }, 'cart',
        { responseCallback: cartStatuses });
      check(res, { 'cart add answered': (r) => [200, 409, 422].includes(r.status) });
      get('/api/cart', 'cart');
    });
    sleep(1 + Math.random() * 2);
  }

  if (buys) {
    group('checkout', () => checkout());
  }
  // Each iteration is a new visitor with an empty cart: k6 starts every iteration with no cookies.
}

/** קנייה: יצירת ההזמנה, ה-callback החתום של נדרים פלוס, ועמוד ההזמנה עד שהיא מסומנת כשולמה. */
function checkout() {
  const res = post('/api/orders', {
    firstName: 'עומס',
    lastName: 'בדיקה',
    phone: '0521234567',
    email: 'load@example.test',
    city: 'אשדוד',
    street: 'הרצל 1',
    acceptTerms: true,
  }, 'checkout', { responseCallback: cartStatuses });
  // 409 = the cart had a line that ran out meanwhile; the visitor would fix the cart, not a server failure.
  if (!check(res, { 'order created': (r) => r.status === 201 || r.status === 409 }) || res.status !== 201) return;

  const order = res.json();
  const created = /[?&]TransactionId=([^&]+)/.exec(order.payment.frameUrl || '')?.[1];
  if (!check(created, { 'payment window opened': (id) => !!id })) return;
  const sent = http.get(`${NEDARIM}/__created/${created}`, { tags: { page: 'fake-nedarim', name: 'fake-nedarim created' } }).json();
  sleep(3 + Math.random() * 5);

  const body = JSON.stringify({
    Status: 'OK',
    ID: String(1000000000 + Math.floor(Math.random() * 8000000000)),
    CreatedTransactionId: created,
    Confirmation: '0123456',
    Amount: sent.Amount,
    Tashloumim: '1',
    Param2: sent.Param2,
    PaymentMethod: 'Card',
  });
  const stamp = String(Math.floor(Date.now() / 1000));
  const started = Date.now();
  const callback = http.post(`${BASE}/api/payments/nedarim/callback?created=${created}`, body, {
    headers: {
      'Content-Type': 'application/json',
      'X-Nedarim-Timestamp': stamp,
      'X-Nedarim-Signature': `v1=${crypto.hmac('sha256', SECRET, `${stamp}.${body}`, 'hex')}`,
    },
    tags: tagsOf('checkout', { name: 'payment callback' }),
  });
  check(callback, { 'callback 200': (r) => r.status === 200 });

  const status = get(`/api/orders/${order.publicToken}/status`, 'checkout', { tags: { name: 'order status' } });
  if (check(status, { 'order paid': (r) => r.status === 200 && r.json('phase') === 'Paid' })) {
    ordersPaid.add(1);
    paymentTime.add(Date.now() - started);
  }
}
