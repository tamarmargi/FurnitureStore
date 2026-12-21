import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import {
  ProductAttributeValueData,
  ProductFormAttribute,
} from '../../../../../../models/admin-product-edit.model';
import { intOf, numberOf, ProductEditState, textOf } from '../../product-edit.state';

/**
 * "מפרט ומידות" (T-42 client, F09, D37): width, depth and height in cm, warranty and care, and a field for every
 * information attribute of the product's categories, by its type — one choice, several choices, a number with its
 * unit, yes/no or text. A hidden attribute (or value) shows only when the product already uses it, so saving does
 * not drop it. Required attributes are marked; the server checks them when publishing.
 */
@Component({
  selector: 'app-product-specs-tab',
  templateUrl: './specs-tab.html',
  styleUrl: '../product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SpecsTab {
  protected readonly state = inject(ProductEditState);
  protected readonly intOf = intOf;
  protected readonly textOf = textOf;

  /** הערך של מאפיין במוצר, או null. */
  protected valueOf(attributeId: number): ProductAttributeValueData | null {
    return this.state.draft().attributes.find((a) => a.attributeId === attributeId) ?? null;
  }

  /** האם להציג שדה: מאפיין פעיל, או מוסתר שכבר יש לו ערך במוצר. */
  protected shown(attribute: ProductFormAttribute): boolean {
    return attribute.isActive || this.valueOf(attribute.attributeId) !== null;
  }

  /** קובע ערך של מאפיין; ערך ריק מסיר אותו מהמוצר. */
  protected setValue(attributeId: number, changes: Partial<ProductAttributeValueData>): void {
    const current = this.valueOf(attributeId) ?? { attributeId, optionIds: null, number: null, bool: null, text: null };
    const next = { ...current, ...changes };
    const empty = !next.optionIds?.length && next.number === null && next.bool === null && !next.text;
    const all = this.state.draft().attributes;
    const exists = all.some((a) => a.attributeId === attributeId);
    // In place, so the order (and the unsaved-changes check) stays as it was.
    const attributes = empty
      ? all.filter((a) => a.attributeId !== attributeId)
      : exists
        ? all.map((a) => (a.attributeId === attributeId ? next : a))
        : [...all, next];
    this.state.patch({ attributes });
  }

  /** הודעת השרת על מאפיין: השרת מסמן אותו לפי המיקום שלו ברשימת הערכים של המוצר ("Attributes[2]"). */
  protected problemOf(attributeId: number): string | null {
    const index = this.state.draft().attributes.findIndex((a) => a.attributeId === attributeId);
    return index < 0 ? null : this.state.problemIn(`Attributes[${index}]`);
  }

  /** שם השדה לקפיצה מסיכום השגיאות. */
  protected fieldOf(attributeId: number): string | null {
    const index = this.state.draft().attributes.findIndex((a) => a.attributeId === attributeId);
    return index < 0 ? null : `attributes[${index}]`;
  }

  /** בחירה אחת מרשימה. */
  protected setOption(attributeId: number, value: string): void {
    this.setValue(attributeId, { optionIds: value ? [Number(value)] : null });
  }

  /** מסמן או מבטל ערך במאפיין עם כמה בחירות. */
  protected toggleOption(attributeId: number, optionId: number, on: boolean): void {
    const ids = (this.valueOf(attributeId)?.optionIds ?? []).filter((id) => id !== optionId);
    this.setValue(attributeId, { optionIds: on ? [...ids, optionId] : ids });
  }

  /** מספר משדה. */
  protected setNumber(attributeId: number, value: string): void {
    this.setValue(attributeId, { number: numberOf(value) });
  }

  /** כן / לא / ריק. */
  protected setBool(attributeId: number, value: string): void {
    this.setValue(attributeId, { bool: value === '' ? null : value === 'true' });
  }
}
