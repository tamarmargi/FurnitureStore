// A stand-in for the Nedarim Plus servers in the end-to-end tests (D83): it opens transactions like CreateTransaction
// and answers an empty transaction history. The tests read what the site sent through /__created/{id}.
import { createServer } from 'node:http';
import { randomBytes } from 'node:crypto';

const port = Number(process.env.FAKE_NEDARIM_PORT ?? 4398);
const created = new Map();
// Transaction ids are unique in the database; the load test keeps its database between runs, so it starts each run
// from a new number (FAKE_NEDARIM_START). The end-to-end database is reseeded on every run.
let next = Number(process.env.FAKE_NEDARIM_START ?? 100000);

/** קורא את גוף הבקשה כטקסט. */
function readBody(req) {
  return new Promise((resolve) => {
    let body = '';
    req.on('data', (chunk) => (body += chunk));
    req.on('end', () => resolve(body));
  });
}

/** עונה JSON. */
function json(res, status, value) {
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' });
  res.end(JSON.stringify(value));
}

createServer(async (req, res) => {
  const url = new URL(req.url ?? '/', `http://localhost:${port}`);
  if (url.pathname === '/health') return json(res, 200, { ok: true });

  if (req.method === 'POST' && url.pathname === '/nedarimplus/V6/Files/WebServices/DebitIframe.aspx'
      && url.searchParams.get('Action') === 'CreateTransaction') {
    const form = Object.fromEntries(new URLSearchParams(await readBody(req)));
    const id = String(++next);
    const key = randomBytes(4).toString('hex');
    created.set(id, { ...form, ID: id, Key: key });
    return json(res, 200, { Status: 'OK', ID: id, Key: key });
  }

  if (url.pathname === '/nedarimplus/Reports/Manage3.aspx') return json(res, 200, []);

  const match = /^\/__created\/(\w+)$/.exec(url.pathname);
  if (match) {
    const transaction = created.get(match[1]);
    return transaction ? json(res, 200, transaction) : json(res, 404, { error: 'unknown transaction' });
  }

  json(res, 404, { error: 'not found' });
}).listen(port, () => console.log(`Fake Nedarim Plus on http://localhost:${port}`));
