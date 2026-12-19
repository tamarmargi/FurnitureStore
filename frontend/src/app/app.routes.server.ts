import { RenderMode, ServerRoute } from '@angular/ssr';

// Every page is rendered per request: prices, stock and content change, so nothing is prerendered at build time.
export const serverRoutes: ServerRoute[] = [
  {
    path: '**',
    renderMode: RenderMode.Server,
  },
];
