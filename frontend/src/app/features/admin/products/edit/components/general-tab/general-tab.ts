import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ProductLabelName } from '../../../../../../models/admin-product-edit.model';
import { ProductEditState, textOf } from '../../product-edit.state';

/** The labels the admin can tick, with "מבצע השבוע" for the home page (D54). */
export const LABEL_CHOICES: readonly { key: ProductLabelName; label: string }[] = [
  { key: 'New', label: 'חדש' },
  { key: 'BestSeller', label: 'רב מכר' },
  { key: 'CustomMade', label: 'בהזמנה אישית' },
  { key: 'WeeklyDeal', label: 'מבצע השבוע (בדף הבית)' },
];

/**
 * "פרטים כלליים" (T-42 client, F26): name, SKU, the short line and description, purchase or price on request, the
 * labels, and the categories with the primary one. Changing the categories reloads the form's attribute fields.
 */
@Component({
  selector: 'app-product-general-tab',
  templateUrl: './general-tab.html',
  styleUrl: '../product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GeneralTab {
  protected readonly state = inject(ProductEditState);
  protected readonly labels = LABEL_CHOICES;
  protected readonly textOf = textOf;
  /** The category tree, loaded once while the form is open (in the form's state). */
  protected readonly categories = this.state.categories;
  protected readonly chosen = computed(() => {
    const ids = new Set(this.state.draft().categoryIds);
    return (this.categories() ?? []).filter((c) => ids.has(c.id));
  });

  /** טוען את עץ הקטגוריות (פעם אחת לכל פתיחה של הטופס). */
  constructor() {
    this.state.loadCategories();
  }

  /** מוסיף או מסיר קטגוריה; הראשונה שנבחרה הופכת לראשית, וקטגוריה ראשית שהוסרה מוחלפת בראשונה שנשארה. */
  protected toggleCategory(id: number, on: boolean): void {
    const d = this.state.draft();
    const categoryIds = on ? [...d.categoryIds.filter((c) => c !== id), id] : d.categoryIds.filter((c) => c !== id);
    const primaryCategoryId =
      d.primaryCategoryId !== null && categoryIds.includes(d.primaryCategoryId) ? d.primaryCategoryId : (categoryIds[0] ?? null);
    this.state.patch({ categoryIds, primaryCategoryId });
    this.state.loadFields().subscribe();
  }

  /** קובע את הקטגוריה הראשית (מהקטגוריות שנבחרו). */
  protected setPrimary(id: number): void {
    this.state.patch({ primaryCategoryId: id });
    this.state.loadFields().subscribe();
  }

  /** מסמן או מבטל תווית. */
  protected toggleLabel(key: ProductLabelName, on: boolean): void {
    const labels = this.state.draft().labels.filter((l) => l !== key);
    this.state.patch({ labels: on ? [...labels, key] : labels });
  }
}
