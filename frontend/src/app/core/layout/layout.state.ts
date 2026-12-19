import { inject, Injectable } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of } from 'rxjs';
import { CategoryNode } from '../../models/category.model';
import { SiteInfo } from '../../models/site.model';
import { CategoriesApiService } from '../../services/categories-api.service';
import { ContentApiService } from '../../services/content-api.service';
import { transferCached } from '../transfer-cached';

/** Used until the site details load, or when the API cannot be reached. */
export const DEFAULT_STORE_NAME = 'פיניש';

/**
 * What the header, menu and footer show, loaded once per page load. On the server the answers are written into the
 * page and the browser reuses them (transferCached), so they are not fetched twice and the menu does not flicker.
 * A failure never breaks the page: the header and footer fall back to the store name and an empty menu.
 */
@Injectable({ providedIn: 'root' })
export class LayoutState {
  readonly site = toSignal<SiteInfo | null>(
    transferCached('layout-site', inject(ContentApiService).getSite()).pipe(
      catchError(() => of(null)),
    ),
    { initialValue: null },
  );

  readonly menu = toSignal(
    transferCached('layout-menu', inject(CategoriesApiService).getTree()).pipe(
      map(menuOnly),
      catchError(() => of<CategoryNode[]>([])),
    ),
    { initialValue: [] },
  );
}

/** משאיר רק קטגוריות שמסומנות "מוצג בתפריט", בכל הרמות. */
export function menuOnly(nodes: CategoryNode[]): CategoryNode[] {
  return nodes
    .filter((node) => node.showInMenu)
    .map((node) => ({ ...node, children: menuOnly(node.children) }));
}
