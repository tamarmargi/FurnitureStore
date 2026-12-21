import { RenderMode, ServerRoute } from '@angular/ssr';

// Every page is rendered per request: prices, stock and content change, so nothing is prerendered at build time.
// The admin area is private and needs the signed-in admin, so it is rendered in the browser only (D58).
export const serverRoutes: ServerRoute[] = [
  {
    path: 'admin/**',
    renderMode: RenderMode.Client,
  },
  {
    path: 'admin',
    renderMode: RenderMode.Client,
  },
  {
    path: '**',
    renderMode: RenderMode.Server,
  },
];
