import { computed, inject, Injectable } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { CategoryNode } from '../../models/category.model';
import { SiteInfo } from '../../models/site.model';
import { CategoriesApiService } from '../../services/categories-api.service';
import { ContentApiService } from '../../services/content-api.service';
import { transferCached } from '../transfer-cached';
import { contentPageLink } from './site-links';

/** The category tree, or where its loading stands. */
export type TreeState = CategoryNode[] | 'loading' | 'error';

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

  /**
   * The whole category tree (visible categories, also those hidden from the menu): 'loading' until it arrives,
   * 'error' when the API failed, so a category page can tell "not found" from "could not load".
   */
  readonly tree = toSignal(
    transferCached('layout-tree', inject(CategoriesApiService).getTree()).pipe(
      catchError(() => of<TreeState>('error')),
    ),
    { initialValue: 'loading' as TreeState },
  );

  readonly menu = computed(() => {
    const tree = this.tree();
    return Array.isArray(tree) ? menuOnly(tree) : [];
  });

  /** The content pages that have content (D73): a page without content is not linked anywhere. */
  readonly pages = computed(() => this.site()?.pages ?? []);

  /** מחזיר את הקישור לעמוד התוכן כשיש בו תוכן, או null (ואז מציגים טקסט בלי קישור). */
  pageLink(slug: string): string | null {
    return this.pages().some((p) => p.slug === slug) ? contentPageLink(slug) : null;
  }
}

/** משאיר רק קטגוריות שמסומנות "מוצג בתפריט", בכל הרמות. */
export function menuOnly(nodes: CategoryNode[]): CategoryNode[] {
  return nodes
    .filter((node) => node.showInMenu)
    .map((node) => ({ ...node, children: menuOnly(node.children) }));
}

/** מחפש קטגוריה לפי הנתיב שלה ומחזיר אותה עם שרשרת האבות (לפירורי הלחם), או null כשאין כזו. */
export function findCategory(
  nodes: CategoryNode[],
  path: string,
): { node: CategoryNode; ancestors: CategoryNode[] } | null {
  for (const node of nodes) {
    if (node.path === path) {
      return { node, ancestors: [] };
    }
    if (path.startsWith(node.path + '/')) {
      const found = findCategory(node.children, path);
      return found && { node: found.node, ancestors: [node, ...found.ancestors] };
    }
  }
  return null;
}
