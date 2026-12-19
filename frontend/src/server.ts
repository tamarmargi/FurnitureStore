import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { join } from 'node:path';
import { SsrRequestContext } from './app/core/ssr-request-context';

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

/**
 * Serve static files from /browser. Build files with a content hash in their name are cached for a year; files
 * with a fixed name (logo, icons) for a day, so a new logo reaches visitors quickly.
 */
const HASHED_FILE = /-[A-Z0-9]{8}\.(js|css|woff2?)$/;
app.use(
  express.static(browserDistFolder, {
    index: false,
    redirect: false,
    setHeaders: (res, path) => {
      res.setHeader(
        'Cache-Control',
        HASHED_FILE.test(path) ? 'public, max-age=31536000, immutable' : 'public, max-age=86400',
      );
    },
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
