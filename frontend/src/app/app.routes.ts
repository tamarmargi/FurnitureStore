import { Routes } from '@angular/router';
import { catalogRoutes } from './features/catalog/catalog.routes';

// Cart, account and content pages are added by their own tasks (T-26 onward); until then those links reach the
// 404 page.
export const routes: Routes = [
  {
    path: '',
    title: 'פיניש · ריהוט ומזרנים',
    loadComponent: () =>
      import('./features/content/components/home-page/home-page').then((m) => m.HomePage),
  },
  ...catalogRoutes,
  {
    path: 'product/:slug',
    loadComponent: () =>
      import('./features/product/components/product-page/product-page').then((m) => m.ProductPage),
  },
  {
    path: '**',
    title: 'העמוד לא נמצא · פיניש',
    loadComponent: () =>
      import('./features/errors/components/not-found-page/not-found-page').then(
        (m) => m.NotFoundPage,
      ),
  },
];
