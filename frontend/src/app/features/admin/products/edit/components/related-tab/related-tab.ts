import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { catchError, debounceTime, distinctUntilChanged, filter, map, of, Subject, switchMap } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AdminProductListItem } from '../../../../../../models/admin-product.model';
import { RelatedProductData } from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { AdminProductsApiService } from '../../../../../../services/admin-products-api.service';
import { ProductEditState } from '../../product-edit.state';

/** The most related products (the server's limit). */
export const MAX_RELATED = 20;

/** The two kinds of related products, as the site shows them. */
export const RELATED_TYPES: readonly { key: RelatedProductData['type']; label: string }[] = [
  { key: 'Similar', label: 'מוצרים דומים' },
  { key: 'Complete', label: 'השלימו את החדר' },
];

/**
 * "משלימים" (T-42 client, F08): search the products by name or SKU and add them as similar products or as ones that
 * complete the room; each can be removed. The names of products already linked are loaded once.
 */
@Component({
  selector: 'app-product-related-tab',
  templateUrl: './related-tab.html',
  styleUrl: '../product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RelatedTab {
  protected readonly state = inject(ProductEditState);
  private readonly products = inject(AdminProductsApiService);
  private readonly editApi = inject(AdminProductEditApiService);
  protected readonly types = RELATED_TYPES;
  protected readonly maxRelated = MAX_RELATED;

  private readonly searches = new Subject<string>();
  protected readonly results = signal<AdminProductListItem[]>([]);
  protected readonly searching = signal(false);
  protected readonly addAs = signal<RelatedProductData['type']>('Similar');
  /** Names of the linked products, by id (kept in the form's state, so opening the tab again asks nothing). */
  protected readonly names = this.state.relatedNames;

  protected readonly linked = computed(() => this.state.draft().related);

  /** מחפש מוצרים (עם המתנה קצרה), וטוען את השמות של מוצרים שכבר מקושרים. */
  constructor() {
    this.searches
      .pipe(
        map((q) => q.trim()),
        debounceTime(350),
        distinctUntilChanged(),
        filter((q) => {
          if (q.length < 2) this.results.set([]);
          return q.length >= 2;
        }),
        switchMap((q) => {
          this.searching.set(true);
          return this.products
            .list({ q, categoryId: null, status: [], stock: null, sort: null, dir: null, page: 1 })
            .pipe(
              map((r) => r.items),
              catchError(() => of([])),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((items) => {
        this.searching.set(false);
        this.results.set(items.filter((p) => p.id !== this.state.id()));
        this.names.update((n) => ({ ...n, ...Object.fromEntries(items.map((p) => [p.id, p.name])) }));
      });

    effect(() => {
      const missing = this.linked().filter((r) => !(r.productId in untracked(this.names)));
      for (const r of missing) {
        this.names.update((n) => ({ ...n, [r.productId]: '…' }));
        this.editApi
          .get(r.productId)
          .pipe(catchError(() => of(null)))
          .subscribe((p) => this.names.update((n) => ({ ...n, [r.productId]: p?.name ?? `מוצר ${r.productId} (נמחק?)` })));
      }
    });
  }

  /** שולח טקסט לחיפוש. */
  protected onSearch(value: string): void {
    this.searches.next(value);
  }

  /** האם מוצר כבר מקושר (מכל סוג). */
  protected isLinked(productId: number): boolean {
    return this.linked().some((r) => r.productId === productId);
  }

  /** מקשר מוצר מתוצאות החיפוש בסוג שנבחר. */
  protected add(product: AdminProductListItem): void {
    if (this.isLinked(product.id) || this.linked().length >= MAX_RELATED) return;
    this.state.patch({ related: [...this.linked(), { productId: product.id, type: this.addAs() }] });
  }

  /** מסיר קישור. */
  protected remove(productId: number): void {
    this.state.patch({ related: this.linked().filter((r) => r.productId !== productId) });
  }

  /** משנה את סוג הקישור. */
  protected setType(productId: number, type: RelatedProductData['type']): void {
    this.state.patch({ related: this.linked().map((r) => (r.productId === productId ? { ...r, type } : r)) });
  }
}
