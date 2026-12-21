import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { ApiError } from '../../../../../core/api-error';
import { AdminAttribute, AttributeDataType } from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';

/** The attribute types, with what each is for (as in the design). */
export const ATTRIBUTE_TYPES: readonly { key: AttributeDataType; label: string; hint: string }[] = [
  { key: 'Option', label: 'בחירה מרשימה', hint: 'ערך אחד מתוך רשימה. צבע, סוג בד' },
  { key: 'MultiOption', label: 'כמה ערכים', hint: 'כמה מהרשימה. "מתאים ל: סלון, חדר אירוח"' },
  { key: 'Number', label: 'מספר', hint: 'עם יחידה. מושבים, דלתות, גובה' },
  { key: 'Boolean', label: 'כן / לא', hint: 'נפתחת למיטה, ארגז מצעים' },
  { key: 'Text', label: 'טקסט חופשי', hint: 'רק לתצוגה. לא מסננים לפיו' },
];

/** A value being written in the dialog. */
interface OptionDraft {
  label: string;
  /** #RRGGBB, or null for no colour circle. */
  hexColor: string | null;
}

/**
 * "מאפיין חדש" (T-49 client, D37, D62): a short dialog — name, type (which decides how the value is filled and
 * filtered), a unit for a number, and for a list the values, each optionally with a colour circle. The attribute goes
 * into the library and is added to the category that opened the dialog.
 */
@Component({
  selector: 'app-new-attribute-dialog',
  templateUrl: './new-attribute-dialog.html',
  styleUrl: './new-attribute-dialog.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NewAttributeDialog {
  private readonly api = inject(AdminAttributesApiService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  readonly created = output<AdminAttribute>();
  protected readonly types = ATTRIBUTE_TYPES;

  protected readonly name = signal('');
  protected readonly type = signal<AttributeDataType>('Option');
  protected readonly unit = signal('');
  protected readonly options = signal<OptionDraft[]>([{ label: '', hexColor: null }]);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  /** פותח את החלון ריק. */
  open(): void {
    this.name.set('');
    this.type.set('Option');
    this.unit.set('');
    this.options.set([{ label: '', hexColor: null }]);
    this.error.set(null);
    this.dialog()?.nativeElement.showModal();
  }

  /** סוגר את החלון (לא בזמן השמירה). */
  protected close(): void {
    if (!this.saving()) this.dialog()?.nativeElement.close();
  }

  /** Escape בזמן השמירה לא סוגר. */
  protected onCancel(event: Event): void {
    if (this.saving()) event.preventDefault();
  }

  /** האם הסוג הוא רשימת ערכים. */
  protected hasOptions(): boolean {
    return this.type() === 'Option' || this.type() === 'MultiOption';
  }

  /** משנה ערך ברשימה. */
  protected setOption(index: number, changes: Partial<OptionDraft>): void {
    this.options.update((list) => list.map((o, i) => (i === index ? { ...o, ...changes } : o)));
  }

  /** מוסיף ערך ריק. */
  protected addOption(): void {
    this.options.update((list) => [...list, { label: '', hexColor: null }]);
  }

  /** מסיר ערך. */
  protected removeOption(index: number): void {
    this.options.update((list) => list.filter((_, i) => i !== index));
  }

  /** בודק ויוצר את המאפיין בספרייה; ההודעה של השרת מוצגת בחלון. */
  protected create(): void {
    const name = this.name().trim();
    const options = this.options().filter((o) => o.label.trim());
    if (!name) {
      this.error.set('חסר שם למאפיין.');
      return;
    }
    if (this.hasOptions() && !options.length) {
      this.error.set('למאפיין מסוג בחירה מרשימה צריך לפחות ערך אחד.');
      return;
    }
    const labels = options.map((o) => o.label.trim().toLowerCase());
    const twice = labels.find((label, i) => labels.indexOf(label) !== i);
    if (this.hasOptions() && twice !== undefined) {
      this.error.set(`הערך "${options[labels.indexOf(twice)].label.trim()}" מופיע פעמיים.`);
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api
      .create({
        name,
        code: null,
        dataType: this.type(),
        unit: this.type() === 'Number' ? this.unit().trim() || null : null,
        isActive: null,
        options: this.hasOptions()
          ? options.map((o) => ({ id: null, label: o.label.trim(), hexColor: o.hexColor, swatchUrl: null, isActive: null }))
          : [],
        rowVersion: null,
      })
      .subscribe({
        next: (attribute) => {
          this.saving.set(false);
          this.close();
          this.created.emit(attribute);
        },
        error: (error: unknown) => {
          this.saving.set(false);
          this.error.set(
            error instanceof ApiError ? (Object.values(error.errors).flat()[0] ?? error.title) : 'היצירה נכשלה.',
          );
        },
      });
  }
}
