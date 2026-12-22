import { Routes } from '@angular/router';

// data.noindex: personal or empty pages that search engines should not keep (T-50, SeoService).
import { accountRoutes } from './features/account/account.routes';
import { adminRoutes } from './features/admin/admin.routes';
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
  ...adminRoutes,
  {
    path: 'cart',
    title: 'סל הקניות · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./features/cart/components/cart-page/cart-page').then((m) => m.CartPage),
  },
  {
    path: 'checkout',
    title: 'פרטים והובלה · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./features/checkout/components/checkout-page/checkout-page').then(
        (m) => m.CheckoutPage,
      ),
  },
  {
    path: 'order/:token',
    title: 'מצב ההזמנה · פיניש',
    data: { noindex: true },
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
    // F24, D68.
    path: 'contact',
    title: 'צור קשר · פיניש',
    loadComponent: () =>
      import('./features/content/components/contact-page/contact-page').then((m) => m.ContactPage),
  },
  {
    path: 'page/:slug',
    loadComponent: () =>
      import('./features/content/components/content-page/content-page').then((m) => m.ContentPage),
  },
  {
    path: '**',
    title: 'העמוד לא נמצא · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./features/errors/components/not-found-page/not-found-page').then(
        (m) => m.NotFoundPage,
      ),
  },
];
