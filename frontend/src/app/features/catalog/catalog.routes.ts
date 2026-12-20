import { Routes, UrlMatchResult, UrlSegment } from '@angular/router';

/** מתאים כתובת /category/a/b/c (עד 3 רמות) ומעביר את הנתיב כולו כפרמטר path. */
export function categoryMatcher(segments: UrlSegment[]): UrlMatchResult | null {
  if (segments.length < 2 || segments.length > 4 || segments[0].path !== 'category') {
    return null;
  }
  const rest = segments.slice(1);
  return {
    consumed: segments,
    posParams: { path: new UrlSegment(rest.map((s) => s.path.toLowerCase()).join('/'), {}) },
  };
}

const loadCatalogPage = () =>
  import('./components/catalog-page/catalog-page').then((m) => m.CatalogPage);

/** Category pages and the sale page share one component (T-21); data.saleMode switches to the sale list. */
export const catalogRoutes: Routes = [
  { matcher: categoryMatcher, loadComponent: loadCatalogPage },
  {
    path: 'sale',
    title: 'מבצעים · פיניש',
    data: { saleMode: true },
    loadComponent: loadCatalogPage,
  },
];
