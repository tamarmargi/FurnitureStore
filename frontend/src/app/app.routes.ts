import { Routes } from '@angular/router';
import { accountRoutes } from './features/account/account.routes';
import { catalogRoutes } from './features/catalog/catalog.routes';

export const routes: Routes = [
  {
    path: '',
    title: 'פיניש · ריהוט ומזרנים',
    loadComponent: () =>
      import('./features/content/components/home-page/home-page').then((m) => m.HomePage),
  },
  ...catalogRoutes,
  ...accountRoutes,
  {
    path: 'cart',
    title: 'סל הקניות · פיניש',
    loadComponent: () =>
      import('./features/cart/components/cart-page/cart-page').then((m) => m.CartPage),
  },
  {
    path: 'checkout',
    title: 'פרטים והובלה · פיניש',
    loadComponent: () =>
      import('./features/checkout/components/checkout-page/checkout-page').then(
        (m) => m.CheckoutPage,
      ),
  },
  {
    path: 'order/:token',
    title: 'מצב ההזמנה · פיניש',
    loadComponent: () =>
      import('./features/checkout/components/order-status-page/order-status-page').then(
        (m) => m.OrderStatusPage,
      ),
  },
  {
    path: 'product/:slug',
    loadComponent: () =>
      import('./features/product/components/product-page/product-page').then((m) => m.ProductPage),
  },
  {
    path: 'store',
    title: 'אולם התצוגה · פיניש',
    loadComponent: () =>
      import('./features/content/components/showroom-page/showroom-page').then(
        (m) => m.ShowroomPage,
      ),
  },
  {
    path: 'page/:slug',
    loadComponent: () =>
      import('./features/content/components/content-page/content-page').then((m) => m.ContentPage),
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
