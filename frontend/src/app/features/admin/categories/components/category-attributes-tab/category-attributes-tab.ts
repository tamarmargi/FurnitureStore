import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { catchError, of } from 'rxjs';
import { ToastService } from '../../../../../core/toast/toast.service';
import {
  AdminAttribute,
  AdminAttributeListItem,
  AttributeUsage,
  CategoryBinding,
} from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { moveItem } from '../../../../../shared/move-item';
import { CategoryEditState } from '../../category-edit.state';
import { ATTRIBUTE_TYPES, NewAttributeDialog } from '../new-attribute-dialog/new-attribute-dialog';

/** How an attribute behaves in the category (D17), as the admin chooses it. */
export const USAGE_CHOICES: readonly { key: AttributeUsage; label: string }[] = [
  { key: 'Info', label: 'מידע בלבד' },
  { key: 'Variant', label: 'יוצר וריאציות (מק״ט, מחיר ומלאי לכל ערך)' },
  { key: 'PriceOption', label: 'תוספת למחיר (הלקוח בוחר)' },
];

/** שם הסוג של מאפיין לתצוגה. */
export function typeLabel(dataType: string): string {
  return ATTRIBUTE_TYPES.find((t) => t.key === dataType)?.label ?? dataType;
}

/**
 * "מאפיינים" of a category (T-49 client, F27, D17, D37, D62): the attributes inherited from the parent categories
 * (read-only, changed there) and the category's own, in the order of the product form, the filters and the specs —
 * changed with the arrows or by dragging. For each: required for publishing, a site filter (not for free text), how
 * it is used (information, variants with SKU, price and stock, or a price option — the last two only for a one-value
 * list), and whether it shows in the specs. Attributes are added from the library or created in a short dialog. The
 * list is saved with its own button.
 */
@Component({
  selector: 'app-category-attributes-tab',
  imports: [NewAttributeDialog],
  templateUrl: './category-attributes-tab.html',
  styleUrl: './category-attributes-tab.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoryAttributesTab {
  protected readonly state = inject(CategoryEditState);
  private readonly attributesApi = inject(AdminAttributesApiService);
  private readonly toast = inject(ToastService);
  private readonly newDialog = viewChild(NewAttributeDialog);
  protected readonly usages = USAGE_CHOICES;
  protected readonly typeLabel = typeLabel;

  protected readonly library = signal<AdminAttributeListItem[] | null>(null);
  protected readonly search = signal('');
  protected readonly dragging = signal<number | null>(null);
  protected readonly over = signal<number | null>(null);

  /** The library attributes that can still be added: active, not bound here or in a parent, matching the search. */
  protected readonly matches = computed(() => {
    const q = this.search().trim().toLowerCase();
    if (!q) return [];
    const bound = new Set([...this.state.inherited(), ...this.state.own()].map((b) => b.attributeId));
    return (this.library() ?? [])
      .filter((a) => a.isActive && !bound.has(a.id))
      .filter((a) => a.name.toLowerCase().includes(q) || a.code.toLowerCase().includes(q))
      .slice(0, 8);
  });

  /** טוען את המאפיינים של הקטגוריה (רק בפעם הראשונה, כדי לא למחוק שינויים) ואת הספרייה. */
  constructor() {
    this.state.loadAttributes();
    this.attributesApi
      .list()
      .pipe(catchError(() => of([])))
      .subscribe((list) => this.library.set(list));
  }

  /** מוסיף מאפיין מהספרייה עם ברירות מחדל (מסנן חוץ מטקסט, במפרט, מידע בלבד). */
  protected add(attribute: Pick<AdminAttributeListItem, 'id' | 'code' | 'name' | 'dataType' | 'unit' | 'isActive'>): void {
    const binding: CategoryBinding = {
      attributeId: attribute.id,
      code: attribute.code,
      name: attribute.name,
      dataType: attribute.dataType,
      unit: attribute.unit,
      attributeIsActive: attribute.isActive,
      isRequired: false,
      isFilter: attribute.dataType !== 'Text',
      usage: 'Info',
      showInSpecs: true,
      fromCategoryId: this.state.id() ?? 0,
      fromCategoryName: this.state.saved()?.name ?? '',
    };
    this.state.own.update((list) => [...list, binding]);
    this.search.set('');
  }

  /** פותח את חלון "מאפיין חדש". */
  protected openNew(): void {
    this.newDialog()?.open();
  }

  /** מאפיין שנוצר בחלון נכנס לספרייה ולקטגוריה. */
  protected onCreated(attribute: AdminAttribute): void {
    this.library.update((list) => [
      ...(list ?? []),
      { ...attribute, optionCount: attribute.options.length, categoryCount: 0, productCount: 0 },
    ]);
    this.add(attribute);
    this.toast.show(`המאפיין "${attribute.name}" נוצר ונוסף. שמרו את המאפיינים.`);
  }

  /** משנה הגדרה של מאפיין בקטגוריה. */
  protected set(index: number, changes: Partial<CategoryBinding>): void {
    this.state.own.update((list) => list.map((b, i) => (i === index ? { ...b, ...changes } : b)));
  }

  /** האם שימוש מתאים לסוג (וריאציה ותוספת מחיר רק לבחירה אחת מרשימה, D17). */
  protected usageAllowed(binding: CategoryBinding, usage: AttributeUsage): boolean {
    return usage === 'Info' || binding.dataType === 'Option';
  }

  /** מסיר מאפיין מהקטגוריה (המאפיין נשאר בספרייה). */
  protected remove(index: number): void {
    this.state.own.update((list) => list.filter((_, i) => i !== index));
  }

  /** מזיז מאפיין מקום אחד למעלה או למטה. */
  protected move(index: number, by: -1 | 1): void {
    this.state.own.update((list) => moveItem(list, index, index + by));
  }

  /** מתחיל גרירה. */
  protected onDragStart(index: number, event: DragEvent): void {
    this.dragging.set(index);
    event.dataTransfer?.setData('text/plain', String(index));
  }

  /** מאפשר שחרור מעל שורה אחרת. */
  protected onDragOver(index: number, event: DragEvent): void {
    if (this.dragging() === null) return;
    event.preventDefault();
    this.over.set(index);
  }

  /** משחרר את השורה הנגררת במקום החדש. */
  protected onDrop(index: number, event: DragEvent): void {
    event.preventDefault();
    const from = this.dragging();
    if (from !== null) this.state.own.update((list) => moveItem(list, from, index));
    this.onDragEnd();
  }

  /** מסיים גרירה. */
  protected onDragEnd(): void {
    this.dragging.set(null);
    this.over.set(null);
  }

  /** שומר את רשימת המאפיינים. */
  protected save(): void {
    this.state.saveAttributes().subscribe((saved) => {
      if (saved) this.toast.show('המאפיינים נשמרו.');
    });
  }
}
