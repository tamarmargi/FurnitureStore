import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { join } from 'node:path';
import { originOf } from './app/core/seo/site-origin';
import { robotsTxt } from './robots';
import { SsrRequestContext } from './app/core/ssr-request-context';
import { cacheControlFor } from './static-cache';

const browserDistFolder = join(import.meta.dirname, '../browser');

const app = express();
const angularApp = new AngularNodeAppEngine();

app.disable('x-powered-by');

/**
 * Basic security headers for the pages and static files. The API sets its own (D43); a full
 * Content-Security-Policy for the site comes with SEO and deployment (T-50, T-71).
 */
app.use((_req, res, next) => {
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.setHeader('X-Frame-Options', 'DENY');
  res.setHeader('Referrer-Policy', 'strict-origin-when-cross-origin');
  res.setHeader('Permissions-Policy', 'camera=(), microphone=(), geolocation=()');
  next();
});

/** Where the server reaches the API (the same variable as app.config.server.ts). */
const apiBaseUrl = (process.env['API_BASE_URL'] ?? 'http://localhost:5281').replace(/\/+$/, '');

/**
 * The sitemap is built by the API from the database (T-50); the site serves it at its own address, where search
 * engines look for it. Cached for an hour, like the catalog behind it.
 */
app.get('/sitemap.xml', async (_req, res) => {
  try {
    const response = await fetch(`${apiBaseUrl}/api/sitemap.xml`, { signal: AbortSignal.timeout(10_000) });
    if (!response.ok) throw new Error(`API answered ${response.status}`);
    res
      .status(200)
      .type('application/xml; charset=utf-8')
      .setHeader('Cache-Control', 'public, max-age=3600')
      .send(await response.text());
  } catch (error) {
    console.error('Sitemap unavailable', error);
    // 503 tells search engines to come back later instead of dropping the pages.
    res.status(503).setHeader('Retry-After', '600').type('text/plain; charset=utf-8').send('');
  }
});

/**
 * The admin area is rendered in the browser only (D58), so the page the server sends has no noindex tag of its own:
 * the header keeps it out of search engines.
 */
app.use('/admin', (_req, res, next) => {
  res.setHeader('X-Robots-Tag', 'noindex, nofollow');
  next();
});

/** robots.txt: personal pages stay out of search engines, and the sitemap address is given in full. */
app.get('/robots.txt', (req, res) => {
  res
    .type('text/plain; charset=utf-8')
    .setHeader('Cache-Control', 'public, max-age=86400')
    .send(robotsTxt(siteOrigin(req)));
});

/**
 * Serve static files from /browser, with Cache-Control from cacheControlFor (static-cache.ts).
 */
app.use(
  express.static(browserDistFolder, {
    index: false,
    redirect: false,
    setHeaders: (res, path) => res.setHeader('Cache-Control', cacheControlFor(path)),
  }),
);

/**
 * Handle all other requests by rendering the Angular application.
 */
app.use((req, res, next) => {
  angularApp
    .handle(req, { forwardedFor: forwardedFor(req) } satisfies SsrRequestContext)
    .then((response) => (response ? writeResponseToNodeResponse(response, res) : next()))
    .catch(next);
});

/** כתובת האתר מ-SITE_URL, ואם אינה מוגדרת, מהבקשה (פיתוח מקומי). */
function siteOrigin(req: express.Request): string {
  return originOf(process.env['SITE_URL']) ?? `${req.protocol}://${req.get('host') ?? 'localhost'}`;
}

/** מחזיר את שרשרת הכתובות של הלקוח: ה-X-Forwarded-For שהתקבל ועוד הכתובת שהשרת רואה. */
function forwardedFor(req: express.Request): string | undefined {
  const received = req.headers['x-forwarded-for'];
  const chain = [
    Array.isArray(received) ? received.join(', ') : received,
    req.socket.remoteAddress,
  ];
  return chain.filter(Boolean).join(', ') || undefined;
}

/**
 * A render that throws gets a plain 500 page: Express's default handler would show the stack trace whenever
 * NODE_ENV is not "production".
 */
app.use(
  (error: unknown, _req: express.Request, res: express.Response, _next: express.NextFunction) => {
    console.error('SSR render failed', error);
    if (!res.headersSent) {
      res.status(500).type('text/plain; charset=utf-8').send('אירעה שגיאה. נסו שוב בעוד רגע.');
    }
  },
);

/**
 * Start the server if this module is the main entry point, or it is ran via PM2.
 * The server listens on the port defined by the `PORT` environment variable, or defaults to 4000.
 */
if (isMainModule(import.meta.url) || process.env['pm_id']) {
  const port = process.env['PORT'] || 4000;
  if (process.env['NODE_ENV'] === 'production' && !originOf(process.env['SITE_URL'])) {
    // Behind a load balancer the request address may be an internal one; canonical links and robots.txt must use
    // the same public address as the API's Store:PublicBaseUrl (the sitemap), D57.
    console.warn('SITE_URL is not set: canonical links and robots.txt use the request address.');
  }
  app.listen(port, (error) => {
    if (error) {
      throw error;
    }

    console.log(`Node Express server listening on http://localhost:${port}`);
  });
}

/**
 * Request handler used by the Angular CLI (for dev-server and during build) or Firebase Cloud Functions.
 */
export const reqHandler = createNodeRequestHandler(app);
