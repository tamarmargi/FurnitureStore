import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Title } from '@angular/platform-browser';
import { categoryLink, SITE_LINKS } from '../../../../core/layout/site-links';
import { findCategory, LayoutState } from '../../../../core/layout/layout.state';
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
 * filters window on small screens.
 */
@Component({
  selector: 'app-catalog-page',
  imports: [
    NgTemplateOutlet,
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
  private readonly filtersDialog = viewChild<ElementRef<HTMLDialogElement>>('filtersDialog');
  /** Whether the small-screen filters window is open (for aria-expanded on its button). */
  protected readonly filtersOpen = signal(false);

  /** The category and its ancestors, or null on the sale page, while the tree loads, or when not found. */
  private readonly found = computed(() => {
    const path = this.list.context().category;
    const tree = this.layout.tree();
    return !this.list.context().saleMode && path && Array.isArray(tree)
      ? findCategory(tree, path)
      : null;
  });

  protected readonly notFound = computed(() => {
    if (this.list.status() === 'notFound') return true;
    return !this.list.context().saleMode && Array.isArray(this.layout.tree()) && !this.found();
  });

  protected readonly title = computed(() =>
    this.list.context().saleMode ? 'מבצעים' : (this.found()?.node.name ?? ''),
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

  /** קובע את כותרת הלשונית לפי הקטגוריה. */
  constructor() {
    const pageTitle = inject(Title);
    effect(() => {
      const title = this.title();
      if (title && !this.notFound()) pageTitle.setTitle(`${title} · פיניש`);
    });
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
