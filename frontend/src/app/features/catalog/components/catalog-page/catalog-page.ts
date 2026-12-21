import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  PLATFORM_ID,
  RESPONSE_INIT,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { isPlatformServer, NgTemplateOutlet } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, map, of, Subject, switchMap } from 'rxjs';
import { categoryLink, SITE_LINKS } from '../../../../core/layout/site-links';
import { findCategory, LayoutState } from '../../../../core/layout/layout.state';
import { pathOf, SeoPage, SeoService } from '../../../../core/seo/seo.service';
import { SITE_ORIGIN } from '../../../../core/seo/site-origin';
import { breadcrumbJsonLd } from '../../../../core/seo/structured-data';
import { TransferCache } from '../../../../core/transfer-cached';
import { CategoriesApiService } from '../../../../services/categories-api.service';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { canonicalQueryParams, categoryIsFilter } from '../../catalog-query';
import { NotFoundPage } from '../../../errors/components/not-found-page/not-found-page';
import { CatalogListState } from '../../catalog-list.state';
import { ActiveFilters } from '../active-filters/active-filters';
import { CatalogHeader, Crumb, SubLink } from '../catalog-header/catalog-header';
import { LoadMore } from '../load-more/load-more';
import { ProductFilters } from '../product-filters/product-filters';
import { ProductGrid } from '../product-grid/product-grid';
import { SortSelect } from '../sort-select/sort-select';

/**
 * A category page (/category/{path}) or the sale page (/sale) (T-21, F03, F05). The list, filters and paging live in
 * CatalogListState; this page adds the header from the category tree, the 404 for an unknown category, and the
 * filters window on small screens. An unknown category whose address moved (D36) answers 301 to its new address
 * instead of 404 (503 when that lookup fails), and an address in capitals moves to the lowercase one; filtered pages are indexed with their filters in the canonical address, without sort and paging
 * (T-50, D57).
 */
@Component({
  selector: 'app-catalog-page',
  imports: [
    NgTemplateOutlet,
    RouterLink,
    CatalogHeader,
    ProductFilters,
    ActiveFilters,
    SortSelect,
    ProductGrid,
    LoadMore,
    NotFoundPage,
  ],
  templateUrl: './catalog-page.html',
  styleUrl: './catalog-page.scss',
  providers: [CatalogListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CatalogPage {
  private readonly layout = inject(LayoutState);
  protected readonly list = inject(CatalogListState);
  protected readonly links = SITE_LINKS;
  private readonly filtersDialog = viewChild<ElementRef<HTMLDialogElement>>('filtersDialog');
  /** Whether the small-screen filters window is open (for aria-expanded on its button). */
  protected readonly filtersOpen = signal(false);

  /** A category page (not the sale or search page). */
  private readonly isCategoryPage = computed(() => !categoryIsFilter(this.list.context()));

  /** The category and its ancestors, or null on the sale / search page, while the tree loads, or when not found. */
  private readonly found = computed(() => {
    const path = this.list.context().category;
    const tree = this.layout.tree();
    return this.isCategoryPage() && path && Array.isArray(tree) ? findCategory(tree, path) : null;
  });

  /** The address has no category (or the API said so); the old-address lookup decides between 301 and 404. */
  private readonly missing = computed(() => {
    if (this.list.status() === 'notFound') return true;
    return this.isCategoryPage() && Array.isArray(this.layout.tree()) && !this.found();
  });

  /** How the old-address lookup of a missing category ended: no redirect (404), or the API failed (503). */
  private readonly lookup = signal<{ path: string; result: 'none' | 'error' } | null>(null);
  private readonly redirectLookups = new Subject<string>();

  /** The lookup result for the category in the address, or null while it runs. */
  private readonly lookupResult = computed(() => {
    const lookup = this.lookup();
    return lookup && lookup.path === this.list.context().category ? lookup.result : null;
  });

  protected readonly notFound = computed(
    () => this.missing() && (!this.isCategoryPage() || this.lookupResult() === 'none'),
  );

  /** The lookup itself failed: a temporary error (503), so search engines keep the old address for now. */
  protected readonly lookupFailed = computed(
    () => this.missing() && this.isCategoryPage() && this.lookupResult() === 'error',
  );

  /** Still looking for the category's new address: nothing is shown yet, so a moved page never flashes a 404. */
  protected readonly checkingRedirect = computed(
    () => this.missing() && !this.notFound() && !this.lookupFailed(),
  );

  protected readonly searchMode = computed(() => this.list.context().searchMode === true);
  /** The search page opened without a text: nothing to search for yet. */
  protected readonly emptySearch = computed(() => this.searchMode() && !this.list.query().q);

  protected readonly title = computed(() => {
    const context = this.list.context();
    if (context.searchMode) {
      const q = this.list.query().q;
      return q ? `תוצאות חיפוש: "${q}"` : 'חיפוש';
    }
    return context.saleMode ? 'מבצעים' : (this.found()?.node.name ?? '');
  });

  /** The main rooms, offered when a search found nothing. */
  protected readonly rooms = computed(() =>
    this.layout.menu().map((room) => ({ label: room.name, link: categoryLink(room.path) })),
  );

  protected readonly crumbs = computed<Crumb[]>(() => [
    { label: 'עמוד הבית', link: SITE_LINKS.home },
    ...(this.found()?.ancestors ?? []).map((a) => ({ label: a.name, link: categoryLink(a.path) })),
  ]);

  /** Quick links: the category's children, or for a leaf its siblings; "הכול" leads to the parent level. */
  protected readonly subLinks = computed<SubLink[]>(() => {
    const found = this.found();
    if (!found) return [];
    const { node, ancestors } = found;
    const parent = ancestors.at(-1);
    const level = node.children.length ? node : parent;
    if (!level || !level.children.length) return [];
    return [
      { label: 'הכול', link: categoryLink(level.path), active: level === node },
      ...level.children.map((c) => ({
        label: c.name,
        link: categoryLink(c.path),
        active: c.path === node.path,
      })),
    ];
  });

  private readonly origin = inject(SITE_ORIGIN);
  private readonly router = inject(Router);

  /**
   * פרטי העמוד למנועי חיפוש: כותרת עם המסננים הפעילים, תיאור, תמונה, כתובת קנונית עם הסינון ופירורי לחם. בחיפוש —
   * noindex. null כשהעמוד עוד לא ידוע או לא נמצא (אז עמוד ה-404 קובע).
   */
  private readonly seoPage = computed<SeoPage | null>(() => {
    const title = this.title();
    if (!title || this.missing()) return null;
    const context = this.list.context();
    if (context.searchMode) return { title, noindex: true };

    const node = this.found()?.node ?? null;
    if (!context.saleMode && !node) return null;
    const base = node ? categoryLink(node.path) : SITE_LINKS.sale;
    const canonical = this.router.serializeUrl(
      this.router.createUrlTree([base], {
        queryParams: canonicalQueryParams(this.list.query(), context),
      }),
    );
    const filters = this.list.chips().map((c) => c.label);
    const name = node?.seoTitle || title;
    return {
      title: filters.length ? `${name} · ${filters.join(', ')}` : name,
      description: node
        ? node.seoDescription || node.topText || categoryDescription(node.name, node.fromPrice)
        : 'כל המבצעים על ריהוט ומזרנים בפיניש, במקום אחד. הובלה והרכבה עד הבית ועד 12 תשלומים.',
      image: node?.imageUrl || node?.bannerUrl,
      canonical,
      jsonLd: node
        ? [
            breadcrumbJsonLd(
              this.crumbs()
                .map((c) => ({ name: c.label, path: c.link }))
                .concat({ name: node.name, path: base }),
              this.origin,
            ),
          ]
        : [],
    };
  });

  private readonly response = inject(RESPONSE_INIT, { optional: true });
  private readonly isServer = isPlatformServer(inject(PLATFORM_ID));

  /**
   * קובע את פרטי העמוד למנועי חיפוש, מחפש כתובת חדשה לקטגוריה שלא נמצאה, ומעביר כתובת באותיות גדולות לכתובת
   * באותיות קטנות (כתובת אחת לכל קטגוריה).
   */
  constructor() {
    const seo = inject(SeoService);
    effect(() => {
      const page = this.seoPage();
      if (page) seo.set(page);
    });
    effect(() => {
      if (!this.lookupFailed()) return;
      untracked(() => seo.noindex('שגיאה בטעינת העמוד'));
      if (this.response) this.response.status = 503;
    });

    this.watchRedirects();
    effect(() => {
      const path = this.list.context().category;
      if (this.missing() && this.isCategoryPage() && path) {
        untracked(() => this.redirectLookups.next(path));
      }
    });
    effect(() => {
      const node = this.found()?.node;
      if (node && untracked(() => pathOf(this.router.url)) !== categoryLink(node.path)) {
        untracked(() => this.moveTo(node.path));
      }
    });
  }

  /** מנסה שוב לחפש את הכתובת החדשה, אחרי שהבדיקה נכשלה. */
  protected retryLookup(): void {
    const path = this.list.context().category;
    if (!path) return;
    this.lookup.set(null);
    this.redirectLookups.next(path);
  }

  /**
   * מחפש בשרת את הכתובת החדשה של קטגוריה שעברה (D36), דרך העמוד שהשרת כבר טען בפעם הראשונה. נמצאה — מעבר אליה עם
   * אותם מסננים; אין הפניה — 404; הבדיקה נכשלה — שגיאה זמנית (503). בקשה לקטגוריה קודמת מבוטלת (switchMap).
   */
  private watchRedirects(): void {
    const api = inject(CategoriesApiService);
    const transfer = inject(TransferCache);
    this.redirectLookups
      .pipe(
        switchMap((path) =>
          transfer.wrap(`category-redirect:${path}`, api.getRedirect(path)).pipe(
            map((target) => ({ path, target, failed: false })),
            catchError(() => of({ path, target: null, failed: true })),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(({ path, target, failed }) => {
        if (this.list.context().category !== path) return;
        if (target) this.moveTo(target);
        else this.lookup.set({ path, result: failed ? 'error' : 'none' });
      });
  }

  /** עובר לקטגוריה בנתיב הנתון עם אותם מסננים: 301 בשרת, ובדפדפן בלי רשומה חדשה בהיסטוריה. */
  private moveTo(path: string): void {
    if (this.isServer && this.response) this.response.status = 301;
    const queryParams = this.router.parseUrl(this.router.url).queryParams;
    void this.router.navigateByUrl(
      this.router.createUrlTree([categoryLink(path)], { queryParams }),
      { replaceUrl: true },
    );
  }

  /** פותח את חלון הסינון במובייל. */
  protected openFilters(): void {
    this.filtersDialog()?.nativeElement.showModal();
    this.filtersOpen.set(true);
  }

  /** סוגר את חלון הסינון במובייל. */
  protected closeFilters(): void {
    this.filtersDialog()?.nativeElement.close();
  }

  /** לחיצה על הרקע המעומעם (ה-dialog עצמו ולא התוכן שלו) סוגרת את חלון הסינון. */
  protected onDialogClick(event: MouseEvent): void {
    if (event.target === this.filtersDialog()?.nativeElement) this.closeFilters();
  }

  /** תמונת הבאנר של הקטגוריה, או null כשאין (אז מוצג פס ירוק). */
  protected bannerUrl(): string | null {
    return this.found()?.node.bannerUrl ?? null;
  }

  /** הטקסט העליון שהמנהלת כתבה לקטגוריה, או null. */
  protected topText(): string | null {
    return this.found()?.node.topText ?? null;
  }
}

const shekel = new ShekelPipe();

/** תיאור לקטגוריה שהמנהלת לא כתבה לה תיאור: השם, "החל מ" כשיש מחיר, הובלה ותשלומים. */
export function categoryDescription(name: string, fromPrice: number | null): string {
  const price = fromPrice === null ? '' : `, החל מ-${shekel.transform(fromPrice)}`;
  return `${name} בפיניש${price}. הובלה והרכבה עד הבית ועד 12 תשלומים.`;
}
