import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { catchError, filter, of, switchMap, tap } from 'rxjs';
import { ProductHistoryEntry } from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { formatDateTime } from '../../../../orders/order-labels';

/** What each change-log action is called. */
export const HISTORY_ACTIONS: Record<string, string> = {
  Created: 'נוצר',
  Updated: 'עודכן',
  Duplicated: 'שוכפל',
  Restored: 'שוחזר',
  // The server writes "Bulk." and the action with a capital first letter (AdminProductCommandService).
  'Bulk.ChangePrice': 'שינוי מחיר (כמה מוצרים)',
  'Bulk.SetSale': 'מבצע (כמה מוצרים)',
  'Bulk.RemoveSale': 'ביטול מבצע (כמה מוצרים)',
  'Bulk.AddCategory': 'הוספה לקטגוריה',
  'Bulk.RemoveCategory': 'הסרה מקטגוריה',
  'Bulk.MoveCategory': 'העברה לקטגוריה',
  'Bulk.Hide': 'הסתרה',
  'Bulk.Show': 'הצגה',
  'Bulk.Delete': 'מחיקה',
};

/** The field names in the log, in Hebrew (an unknown one is shown as it is). */
export const HISTORY_FIELDS: Record<string, string> = {
  Name: 'שם',
  Sku: 'מק״ט',
  Slug: 'כתובת',
  ShortLine: 'שורת תיאור',
  Description: 'תיאור',
  CareInstructions: 'הוראות טיפול',
  BrandId: 'מותג',
  Categories: 'קטגוריות',
  CategoryIds: 'קטגוריות',
  PrimaryCategoryId: 'קטגוריה ראשית',
  SaleType: 'סוג מכירה',
  Status: 'מצב',
  Labels: 'תוויות',
  WarrantyYears: 'אחריות',
  LeadTimeMinDays: 'זמן אספקה מינימלי',
  LeadTimeMaxDays: 'זמן אספקה מקסימלי',
  Width: 'רוחב',
  Depth: 'עומק',
  Height: 'גובה',
  DeliveryFee: 'מחיר הובלה',
  VideoUrl: 'סרטון',
  SeoTitle: 'כותרת SEO',
  SeoDescription: 'תיאור SEO',
  Variants: 'וריאציות',
  PriceOptions: 'אפשרויות מחיר',
  Addons: 'תוספות',
  Attributes: 'מאפיינים',
  Images: 'תמונות',
  Related: 'מוצרים משלימים',
  // The bulk actions' values (AdminProductCommandService).
  Percent: 'אחוז',
  CategoryId: 'קטגוריה',
};

/** שם השדה בעברית. השרת כותב את המפתחות באות ראשונה קטנה (name, sku), ולכן ההשוואה בלי תלות באות הראשונה. */
export function historyFieldLabel(field: string): string {
  return HISTORY_FIELDS[field] ?? HISTORY_FIELDS[field.charAt(0).toUpperCase() + field.slice(1)] ?? field;
}

/**
 * "היסטוריה" (T-42 client, R7, F26): the product's changes in the last 90 days — who, when and which fields (before
 * and after) — with "שחזור" on versions that can be restored (everything except stock and status). Loaded when the
 * tab opens and again after each save.
 */
@Component({
  selector: 'app-product-history-tab',
  templateUrl: './history-tab.html',
  styleUrls: ['../product-tabs.scss', './history-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HistoryTab {
  private readonly api = inject(AdminProductEditApiService);
  readonly productId = input.required<number>();
  /** Bumped by the page after a save or restore, so the log loads again. */
  readonly version = input('');
  readonly restoreRequested = output<ProductHistoryEntry>();

  protected readonly entries = signal<ProductHistoryEntry[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly actions = HISTORY_ACTIONS;
  protected readonly fieldLabel = historyFieldLabel;
  protected readonly formatDateTime = formatDateTime;

  /** טוען את היומן בכל פעם שהמוצר או הגרסה שלו משתנים. */
  constructor() {
    toObservable(this.version)
      .pipe(
        filter(() => this.productId() > 0),
        tap(() => this.failed.set(false)),
        switchMap(() =>
          this.api.history(this.productId()).pipe(
            catchError(() => {
              this.failed.set(true);
              return of(null);
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((entries) => this.entries.set(entries));
  }
}
