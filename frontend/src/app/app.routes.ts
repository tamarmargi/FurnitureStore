import { Routes } from '@angular/router';
import { catalogRoutes } from './features/catalog/catalog.routes';

// Checkout, account and content pages are added by their own tasks; until then those links reach the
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
    path: 'cart',
    title: 'סל הקניות · פיניש',
    loadComponent: () =>
      import('./features/cart/components/cart-page/cart-page').then((m) => m.CartPage),
  },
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
