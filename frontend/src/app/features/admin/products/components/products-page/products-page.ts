import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, filter, map, of, Subject } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { BulkUpdateResult } from '../../../../../models/admin-common.model';
import { AdminProductListItem, BulkProductAction, ProductStatusName } from '../../../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { ShekelPipe } from '../../../../../shared/pipes/shekel.pipe';
import { formatDateTime } from '../../../orders/order-labels';
import {
  BULK_ACTIONS,
  categoryOptions,
  PRODUCT_STATUS_LABELS,
  priceExample,
} from '../../product-labels';
import { defaultDir, ProductSort, ProductsListState } from '../../products-list.state';

/** Waiting time before the search box searches. */
export const PRODUCT_SEARCH_DEBOUNCE_MS = 400;

/** How many product names the confirm window lists before "ועוד N". */
export const NAMES_SHOWN = 10;

/** A column header that sorts. */
interface SortColumn {
  key: ProductSort;
  label: string;
}

/**
 * The admin products screen, /admin/products (T-41 client, F26, D38, D60): every product, also drafts and hidden ones,
 * with search by name or SKU, filters by category, status and stock, sortable columns and paging — all on the server.
 * Ticked products can get a price change or sale in percent (the confirm window shows one product's price before and
 * after, rounded like the server), be added to, removed from or moved to a category, hidden, shown or deleted (the
 * window lists the names and says deleting is permanent). The edit form comes in its own task.
 */
@Component({
  selector: 'app-products-page',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './products-page.html',
  styleUrl: './products-page.scss',
  providers: [ProductsListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductsPage {
  protected readonly list = inject(ProductsListState);
  protected readonly statusLabels = PRODUCT_STATUS_LABELS;
  protected readonly statuses = Object.keys(PRODUCT_STATUS_LABELS) as ProductStatusName[];
  protected readonly actions = BULK_ACTIONS;
  protected readonly formatDateTime = formatDateTime;
  protected readonly namesShown = NAMES_SHOWN;
  protected readonly columns: readonly SortColumn[] = [
    { key: 'name', label: 'מוצר' },
    { key: 'price', label: 'מחיר' },
    { key: 'updatedAt', label: 'עודכן' },
  ];

  private readonly confirmDialog = viewChild<ElementRef<HTMLDialogElement>>('confirm');
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('search');
  private readonly resultNotice = viewChild<ElementRef<HTMLElement>>('resultNotice');
  private readonly injector = inject(Injector);
  private readonly searches = new Subject<string>();

  /** The category tree for the filter and the category actions; empty when it could not load. */
  protected readonly categories = toSignal(
    inject(AdminCategoriesApiService)
      .tree()
      .pipe(
        map(categoryOptions),
        catchError(() => of([])),
      ),
    { initialValue: [] },
  );

  protected readonly action = signal<BulkProductAction>('changePrice');
  protected readonly percent = signal<number | null>(null);
  protected readonly categoryId = signal<number | null>(null);
  protected readonly tried = signal(false);
  protected readonly busy = signal(false);
  protected readonly result = signal<BulkUpdateResult | null>(null);
  /** The action whose result is shown ("נמחקו" after a delete). */
  protected readonly resultAction = signal<BulkProductAction | null>(null);
  protected readonly bulkError = signal<string | null>(null);
  /** The names of the products in the last bulk action, to name the ones that failed. */
  private bulkNames = new Map<number, string>();

  protected readonly selectedCount = computed(() => this.list.selected().size);
  protected readonly actionInfo = computed(() => BULK_ACTIONS.find((a) => a.action === this.action())!);

  /** What is wrong with the action's field, or null when it can run. */
  protected readonly inputError = computed(() => {
    const info = this.actionInfo();
    if (info.input === 'category') return this.categoryId() === null ? 'יש לבחור קטגוריה.' : null;
    if (info.input !== 'percent') return null;
    const p = this.percent();
    if (p === null || !Number.isFinite(p)) return 'יש לכתוב אחוז.';
    if (info.action === 'changePrice' && p === 0) return 'שינוי של 0% לא משנה כלום.';
    if (p < info.min! || p > info.max!) return `האחוז חייב להיות בין ${info.min} ל-${info.max}.`;
    return null;
  });

  protected readonly example = computed(() =>
    priceExample(this.action(), this.percent(), this.list.selectedItems()),
  );
  protected readonly categoryName = computed(
    () => this.categories().find((c) => c.id === this.categoryId())?.label.replace(/^(— )+/, '') ?? '',
  );
  protected readonly failures = computed(() =>
    (this.result()?.results ?? [])
      .filter((r) => r.result !== 'updated' && r.result !== 'deleted')
      .map((r) => ({
        id: r.id,
        name: this.bulkNames.get(r.id) ?? `#${r.id}`,
        error: r.error ?? (r.result === 'notFound' ? 'המוצר כבר לא קיים.' : 'לא עודכן.'),
      })),
  );

  /**
   * מחבר את שדה החיפוש לכתובת (עם המתנה, ורק טקסט ששונה ממה שבכתובת), ומנקה את הודעת הפעולה האחרונה כשהסינון
   * משתנה.
   */
  constructor() {
    this.searches
      .pipe(
        debounceTime(PRODUCT_SEARCH_DEBOUNCE_MS),
        map((q) => q.trim() || null),
        filter((q) => q !== this.list.query().q),
        takeUntilDestroyed(),
      )
      .subscribe((q) => void this.list.update({ q }));

    effect(() => {
      this.list.query();
      untracked(() => {
        this.result.set(null);
        this.bulkError.set(null);
      });
    });

    // The search box shows the address's text only when it differs from what is typed (Back, "ניקוי"), so the
    // trimmed text never replaces a space the admin is in the middle of typing.
    effect(() => {
      const q = this.list.query().q ?? '';
      const input = this.searchInput()?.nativeElement;
      if (input && input.value.trim() !== q) input.value = q;
    });
  }

  /** שולח את טקסט החיפוש (אחרי ההמתנה). */
  protected onSearch(value: string): void {
    this.searches.next(value);
  }

  /** משנה מסנן מהרשימות הנפתחות. */
  protected onFilter(key: 'categoryId' | 'status' | 'stock', value: string): void {
    if (key === 'categoryId') void this.list.update({ categoryId: value ? Number(value) : null });
    else if (key === 'status') void this.list.update({ status: value ? [value as ProductStatusName] : [] });
    else void this.list.update({ stock: value === 'inStock' || value === 'outOfStock' ? value : null });
  }

  /** מנקה את כל המסננים. */
  protected clearFilters(): void {
    void this.list.update({ q: null, categoryId: null, status: [], stock: null });
  }

  /** הכיוון של עמודת המיון הנוכחית, ל-aria-sort. */
  protected ariaSort(column: ProductSort): 'ascending' | 'descending' | null {
    const { sort, dir } = this.list.query();
    const current = sort ?? 'updatedAt';
    if (current !== column) return null;
    return (dir ?? defaultDir(current)) === 'asc' ? 'ascending' : 'descending';
  }

  /** בוחר פעולה ומאפס את השדה שלה. */
  protected chooseAction(action: BulkProductAction): void {
    this.action.set(action);
    this.percent.set(null);
    this.categoryId.set(null);
    this.tried.set(false);
  }

  /** קורא אחוז מהשדה (ריק = אין). */
  protected onPercent(value: string): void {
    const n = value.trim() === '' ? null : Number(value);
    this.percent.set(n !== null && Number.isFinite(n) ? n : null);
  }

  /** פותח את חלון האישור, אם יש מוצרים מסומנים והשדה תקין. */
  protected review(): void {
    this.tried.set(true);
    if (!this.selectedCount() || this.inputError()) return;
    this.confirmDialog()?.nativeElement.showModal();
  }

  /** סוגר את חלון האישור בלי לעשות דבר. בזמן שהפעולה רצה אי אפשר לסגור, כדי שלא ייראה כאילו בוטלה. */
  protected cancelConfirm(): void {
    if (this.busy()) return;
    this.confirmDialog()?.nativeElement.close();
  }

  /** Escape בזמן שהפעולה רצה לא סוגר את החלון. */
  protected onDialogCancel(event: Event): void {
    if (this.busy()) event.preventDefault();
  }

  /** מריץ את הפעולה, סוגר את החלון ומציג כמה מוצרים עודכנו ואילו לא. */
  protected apply(): void {
    if (this.busy()) return;
    const info = this.actionInfo();
    this.bulkNames = new Map(this.list.selectedItems().map((p) => [p.id, p.name]));
    this.busy.set(true);
    this.result.set(null);
    this.bulkError.set(null);
    this.list
      .bulk(
        info.action,
        info.input === 'percent' ? this.percent() : null,
        info.input === 'category' ? this.categoryId() : null,
      )
      .subscribe({
        next: (result) => {
          this.busy.set(false);
          this.cancelConfirm();
          this.result.set(result);
          this.resultAction.set(info.action);
          this.tried.set(false);
          // The bulk bar goes away with the ticks: the focus moves to the result instead of the page's start.
          afterNextRender(() => this.resultNotice()?.nativeElement.focus(), { injector: this.injector });
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.cancelConfirm();
          this.bulkError.set(error instanceof ApiError ? error.title : 'הפעולה נכשלה. נסו שוב.');
        },
      });
  }

  /** תיאור תיבת הסימון של שורה. */
  protected rowLabel(product: AdminProductListItem): string {
    return `סימון ${product.name}`;
  }

  /** מעביר לעמוד אחר ברשימה. */
  protected goToPage(page: number): void {
    void this.list.update({ page });
  }
}
