import { Routes } from '@angular/router';
import { adminGuard } from './admin.guard';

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
        path: '**',
        title: 'העמוד לא נמצא · ניהול',
        loadComponent: () =>
          import('../errors/components/not-found-page/not-found-page').then((m) => m.NotFoundPage),
      },
    ],
  },
];
