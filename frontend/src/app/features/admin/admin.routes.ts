import { Routes } from '@angular/router';
import { adminGuard } from './admin.guard';
import { unsavedChangesGuard } from '../../shared/unsaved-changes.guard';

/**
 * The admin area, /admin (T-40 client, D58): admins only, rendered in the browser only (app.routes.server.ts) and
 * noindex. Each screen is added under the layout as its task is built.
 */
export const adminRoutes: Routes = [
  {
    path: 'admin',
    canActivate: [adminGuard],
    data: { noindex: true },
    loadComponent: () =>
      import('./components/admin-layout/admin-layout').then((m) => m.AdminLayout),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'לוח בקרה · ניהול',
        loadComponent: () =>
          import('./components/dashboard-page/dashboard-page').then((m) => m.DashboardPage),
      },
      {
        path: 'orders',
        title: 'הזמנות · ניהול',
        loadComponent: () =>
          import('./orders/components/orders-page/orders-page').then((m) => m.OrdersPage),
        children: [
          {
            path: ':id',
            title: 'הזמנה · ניהול',
            loadComponent: () =>
              import('./orders/components/order-panel/order-panel').then((m) => m.OrderPanel),
          },
        ],
      },
      {
        path: 'payments',
        title: 'תשלומים לבדיקה · ניהול',
        loadComponent: () =>
          import('./payments/components/payments-page/payments-page').then((m) => m.PaymentsPage),
      },
      {
        path: 'products',
        title: 'מוצרים · ניהול',
        loadComponent: () =>
          import('./products/components/products-page/products-page').then((m) => m.ProductsPage),
      },
      {
        // "new" or a product id (T-42 client, D61).
        path: 'products/:id',
        title: 'עריכת מוצר · ניהול',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () =>
          import('./products/edit/components/product-edit-page/product-edit-page').then((m) => m.ProductEditPage),
      },
      {
        path: 'categories',
        title: 'קטגוריות · ניהול',
        loadComponent: () =>
          import('./categories/components/categories-page/categories-page').then((m) => m.CategoriesPage),
      },
      {
        // "new" (with ?parent=) or a category id (T-43, T-49 client, D62).
        path: 'categories/:id',
        title: 'עריכת קטגוריה · ניהול',
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () =>
          import('./categories/components/category-edit-page/category-edit-page').then((m) => m.CategoryEditPage),
      },
      {
        path: 'attributes',
        title: 'ספריית מאפיינים · ניהול',
        loadComponent: () =>
          import('./attributes/components/attributes-page/attributes-page').then((m) => m.AttributesPage),
        children: [
          {
            // "new" or an attribute id (T-49 client, D63).
            path: ':id',
            title: 'מאפיין · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () =>
              import('./attributes/components/attribute-panel/attribute-panel').then((m) => m.AttributePanel),
          },
        ],
      },
      {
        // One screen with four parts, each at its own address (T-46 client, D64).
        path: 'content',
        loadComponent: () =>
          import('./content/components/content-page/content-page').then((m) => m.ContentPage),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'store' },
          {
            path: 'store',
            title: 'פרטי החנות · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () =>
              import('./content/components/store-details-tab/store-details-tab').then((m) => m.StoreDetailsTab),
          },
          {
            path: 'top-bar',
            title: 'פס עליון · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () => import('./content/components/top-bar-tab/top-bar-tab').then((m) => m.TopBarTab),
          },
          {
            path: 'banners',
            title: 'באנרים · ניהול',
            loadComponent: () => import('./content/components/banners-tab/banners-tab').then((m) => m.BannersTab),
            children: [
              {
                // "new" or a banner id.
                path: ':id',
                title: 'באנר · ניהול',
                canDeactivate: [unsavedChangesGuard],
                loadComponent: () =>
                  import('./content/components/banner-panel/banner-panel').then((m) => m.BannerPanel),
              },
            ],
          },
          {
            path: 'pages',
            title: 'עמודי תוכן · ניהול',
            loadComponent: () => import('./content/components/pages-tab/pages-tab').then((m) => m.PagesTab),
          },
          {
            path: 'pages/:slug',
            title: 'עריכת עמוד · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () => import('./content/components/page-edit/page-edit').then((m) => m.PageEdit),
          },
        ],
      },
      {
        path: 'coupons',
        title: 'קופונים · ניהול',
        loadComponent: () => import('./coupons/components/coupons-page/coupons-page').then((m) => m.CouponsPage),
        children: [
          {
            // "new" (with ?copy= to duplicate) or a coupon id (T-47 client, D65).
            path: ':id',
            title: 'קופון · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () => import('./coupons/components/coupon-panel/coupon-panel').then((m) => m.CouponPanel),
          },
        ],
      },
      {
        path: 'leads',
        title: 'פניות · ניהול',
        loadComponent: () => import('./leads/components/leads-page/leads-page').then((m) => m.LeadsPage),
        children: [
          {
            // A lead id (T-24 admin client, D66).
            path: ':id',
            title: 'פנייה · ניהול',
            canDeactivate: [unsavedChangesGuard],
            loadComponent: () => import('./leads/components/lead-panel/lead-panel').then((m) => m.LeadPanel),
          },
        ],
      },
      {
        // T-48 client, D67.
        path: 'users',
        title: 'משתמשי ניהול · ניהול',
        loadComponent: () => import('./users/components/users-page/users-page').then((m) => m.UsersPage),
      },
      {
        // R7, D70.
        path: 'change-log',
        title: 'יומן שינויים · ניהול',
        loadComponent: () =>
          import('./change-log/components/change-log-page/change-log-page').then((m) => m.ChangeLogPage),
      },
      {
        path: '**',
        title: 'העמוד לא נמצא · ניהול',
        loadComponent: () =>
          import('../errors/components/not-found-page/not-found-page').then((m) => m.NotFoundPage),
      },
    ],
  },
];
