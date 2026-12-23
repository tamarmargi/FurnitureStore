import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminAttribute, AttributeDataType, SaveAttributeRequest } from '../../../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { Icon } from '../../../../../shared/components/icon/icon';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { moveItem } from '../../../../../shared/move-item';
import { ATTRIBUTE_TYPES } from '../../../categories/components/new-attribute-dialog/new-attribute-dialog';
import { AttributesListState } from '../../attributes-list.state';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** A value in the form: an existing one keeps its id and how many products use it. */
export interface ValueDraft {
  id: number | null;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
  isActive: boolean;
  productCount: number;
}

/** The attribute in the form. */
export interface AttributeDraft {
  name: string;
  code: string;
  dataType: AttributeDataType;
  unit: string;
  isActive: boolean;
  options: ValueDraft[];
}

/** טופס ריק למאפיין חדש: בחירה מרשימה עם ערך ריק אחד. */
export function emptyAttribute(): AttributeDraft {
  return { name: '', code: '', dataType: 'Option', unit: '', isActive: true, options: [newValue()] };
}

/** ערך חדש ריק. */
export function newValue(): ValueDraft {
  return { id: null, label: '', hexColor: null, swatchUrl: null, isActive: true, productCount: 0 };
}

/** הטופס מתוך המאפיין כפי שהשרת החזיר. */
export function toDraft(a: AdminAttribute): AttributeDraft {
  return {
    name: a.name,
    code: a.code,
    dataType: a.dataType,
    unit: a.unit ?? '',
    isActive: a.isActive,
    options: a.options.map((o) => ({ ...o })),
  };
}

/** בקשת השמירה מהטופס: ערכים רק לרשימה, יחידה רק למספר, קוד רק ביצירה. */
export function toRequest(d: AttributeDraft, isNew: boolean, rowVersion: string | null): SaveAttributeRequest {
  const hasOptions = d.dataType === 'Option' || d.dataType === 'MultiOption';
  return {
    name: d.name.trim(),
    code: isNew ? d.code.trim() || null : null,
    dataType: d.dataType,
    unit: d.dataType === 'Number' ? d.unit.trim() || null : null,
    isActive: d.isActive,
    options: hasOptions
      ? d.options
          .filter((o) => o.id !== null || o.label.trim())
          .map((o) => ({ id: o.id, label: o.label.trim(), hexColor: o.hexColor, swatchUrl: o.swatchUrl, isActive: o.isActive }))
      : [],
    rowVersion,
  };
}

/**
 * An attribute in a side panel over the library (T-49 client, D37, D63): name, type (locked once products use it,
 * except a one-value list becoming a several-values list), a unit for a number, hidden or active, and for a list the
 * values in order (arrows or dragging), each with a colour circle or a fabric picture. A value products use cannot be
 * removed — the panel offers hiding instead and says how many products use it; the same for the whole attribute.
 * A 409 shows the current attribute; leaving with unsaved changes asks first (closing, Back, another attribute, or
 * closing the browser tab).
 */
@Component({
  selector: 'app-attribute-panel',
  imports: [Icon],
  templateUrl: './attribute-panel.html',
  styleUrl: './attribute-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AttributePanel implements HasUnsavedChanges {
  private readonly api = inject(AdminAttributesApiService);
  private readonly images = inject(AdminImagesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly list = inject(AttributesListState, { optional: true });
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly opener = this.document.activeElement as HTMLElement | null;
  protected readonly types = ATTRIBUTE_TYPES;

  protected readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  protected readonly saved = signal<AdminAttribute | null>(null);
  protected readonly draft = signal<AttributeDraft>(emptyAttribute());
  private readonly baseline = signal(JSON.stringify(emptyAttribute()));
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conflict = signal<AdminAttribute | null>(null);
  /** The values whose fabric picture is uploading (by object, so moving values meanwhile is safe). */
  protected readonly uploading = signal<ReadonlySet<ValueDraft>>(new Set());
  /** The value whose grip was pressed: only that row can be dragged (the name field stays selectable). */
  protected readonly dragArmed = signal<number | null>(null);
  protected readonly dragging = signal<number | null>(null);
  protected readonly over = signal<number | null>(null);
  private closing = false;

  protected readonly isNew = computed(() => this.saved() === null);
  protected readonly dirty = computed(() => JSON.stringify(this.draft()) !== this.baseline());
  /** The categories the attribute is bound to, by name. */
  protected readonly categoryNames = computed(() => (this.saved()?.categories ?? []).map((c) => c.name).join(', '));
  protected readonly hasOptions = computed(() => ['Option', 'MultiOption'].includes(this.draft().dataType));
  /** The types the admin may pick: all for a new or unused attribute; once used, only its own (and list → several). */
  protected readonly allowedTypes = computed(() => {
    const saved = this.saved();
    if (!saved?.typeLocked) return this.types;
    return this.types.filter((t) => t.key === saved.dataType || (saved.dataType === 'Option' && t.key === 'MultiOption'));
  });

  /** טוען את המאפיין לפי הכתובת ("new" = חדש), פותח את החלון ומחזיר את הפוקוס בסגירה. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => params.get('id')),
        switchMap((id) => {
          this.error.set(null);
          this.conflict.set(null);
          if (id === 'new' || id === null) return of({ attribute: null, failed: null as number | null });
          if (Number(id) === this.saved()?.id) return of(null);
          this.status.set('loading');
          return this.api.get(Number(id)).pipe(
            map((attribute) => ({ attribute, failed: null as number | null })),
            catchError((e: unknown) => of({ attribute: null, failed: e instanceof ApiError ? e.status : 0 })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (!result) return;
        if (result.failed !== null) {
          this.status.set(result.failed === 404 ? 'notFound' : 'error');
          return;
        }
        if (result.attribute) this.adopt(result.attribute);
        else this.startNew();
        this.status.set('ready');
      });

    afterNextRender(() => this.show());
    const window = this.document.defaultView;
    const beforeUnload = (event: BeforeUnloadEvent) => {
      if (this.dirty()) event.preventDefault();
    };
    window?.addEventListener('beforeunload', beforeUnload);
    inject(DestroyRef).onDestroy(() => {
      window?.removeEventListener('beforeunload', beforeUnload);
      if (this.opener?.isConnected) this.opener.focus();
    });
  }

  /** האם אפשר לצאת (Guard היציאה): בלי שינויים, או אחרי אישור שלא לשמור. */
  async canLeave(): Promise<boolean> {
    return !this.dirty() || (await this.confirmer.ask('יש שינויים שלא נשמרו. לסגור בלי לשמור?', { confirmLabel: 'סגירה בלי לשמור' }));
  }

  /** משנה חלק מהטופס. */
  protected patch(changes: Partial<AttributeDraft>): void {
    this.draft.update((d) => ({ ...d, ...changes }));
  }

  /** משנה ערך ברשימה (במקום, כך שהאובייקט נשאר אותו אובייקט להעלאות שרצות). */
  protected setValue(index: number, changes: Partial<ValueDraft>): void {
    const options = [...this.draft().options];
    const value = options[index];
    if (!value) return;
    Object.assign(value, changes);
    this.patch({ options });
  }

  /** מוסיף ערך ריק בסוף. */
  protected addValue(): void {
    this.patch({ options: [...this.draft().options, newValue()] });
  }

  /** מסיר ערך שאף מוצר לא משתמש בו. */
  protected removeValue(index: number): void {
    if (this.draft().options[index]?.productCount) return;
    this.patch({ options: this.draft().options.filter((_, i) => i !== index) });
  }

  /** מזיז ערך מקום אחד למעלה או למטה. */
  protected moveValue(index: number, by: -1 | 1): void {
    this.patch({ options: moveItem(this.draft().options, index, index + by) });
  }

  /** עיגול צבע במקום תמונה (או בלי שניהם). */
  protected useColour(index: number, on: boolean): void {
    this.setValue(index, { hexColor: on ? '#888888' : null, swatchUrl: on ? null : this.draft().options[index].swatchUrl });
  }

  /**
   * מעלה תמונת בד לערך (במקום עיגול צבע). התמונה נכנסת לאותו ערך גם אם הסדר השתנה בינתיים, ולא נכנסת בכלל אם
   * הערך הוסר; עד שההעלאה מסתיימת אי אפשר לשמור.
   */
  protected uploadSwatch(index: number, input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    const target = this.draft().options[index];
    if (!file || !target) return;
    if (file.size > 20 * 1024 * 1024) {
      this.error.set(`הקובץ ${file.name} גדול מ-20MB.`);
      return;
    }
    const done = () => this.uploading.update((s) => new Set([...s].filter((v) => v !== target)));
    this.uploading.update((s) => new Set([...s, target]));
    this.images.upload([file], 'swatches').subscribe({
      next: ([image]) => {
        // The same object (edits change it in place), wherever it moved; gone = the value was removed.
        const now = this.draft().options.findIndex((o) => o === target || (o.id !== null && o.id === target.id));
        done();
        if (image && now >= 0) this.setValue(now, { swatchUrl: image.url, hexColor: null });
      },
      error: (e: unknown) => {
        done();
        this.error.set(e instanceof ApiError ? (Object.values(e.errors).flat()[0] ?? e.title) : 'ההעלאה נכשלה.');
      },
    });
  }

  /** האם תמונה של הערך הזה בהעלאה. */
  protected isUploading(value: ValueDraft): boolean {
    return [...this.uploading()].some((v) => v === value || (v.id !== null && v.id === value.id));
  }

  /** מתחיל גרירה של ערך (רק מהידית). */
  protected onDragStart(index: number, event: DragEvent): void {
    if (this.dragArmed() !== index) {
      event.preventDefault();
      return;
    }
    this.dragging.set(index);
    event.dataTransfer?.setData('text/plain', String(index));
  }

  /** מאפשר שחרור מעל ערך אחר. */
  protected onDragOver(index: number, event: DragEvent): void {
    if (this.dragging() === null) return;
    event.preventDefault();
    this.over.set(index);
  }

  /** משחרר את הערך במקום החדש. */
  protected onDrop(index: number, event: DragEvent): void {
    event.preventDefault();
    const from = this.dragging();
    if (from !== null) this.patch({ options: moveItem(this.draft().options, from, index) });
    this.onDragEnd();
  }

  /** מסיים גרירה. */
  protected onDragEnd(): void {
    this.dragging.set(null);
    this.over.set(null);
    this.dragArmed.set(null);
  }

  /** בודק ושומר (יצירה או עדכון); מאפיין חדש עובר לכתובת שלו. */
  protected async save(): Promise<void> {
    const d = this.draft();
    const problem = this.check(d);
    if (problem) {
      this.error.set(problem);
      return;
    }
    const saved = this.saved();
    // A list that becomes a number, yes/no or text loses its values on the server: say so first.
    const dropped = saved && ['Option', 'MultiOption'].includes(saved.dataType) && !this.hasOptions() ? saved.options.length : 0;
    if (dropped && !(await this.confirmer.ask(`בשינוי הסוג ${dropped} הערכים של המאפיין יימחקו. להמשיך?`, { danger: true }))) {
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.conflict.set(null);
    const request = toRequest(d, !saved, saved?.rowVersion ?? null);
    const call = saved ? this.api.update(saved.id, request) : this.api.create(request);
    call.subscribe({
      next: (attribute) => {
        this.saving.set(false);
        this.adopt(attribute);
        this.list?.reload();
        this.toast.show(saved ? 'המאפיין נשמר.' : 'המאפיין נוצר.');
        if (!saved) void this.router.navigate(['..', attribute.id], { relativeTo: this.route, replaceUrl: true });
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = e instanceof ApiError ? (e.body as { current?: AdminAttribute } | null)?.current : null;
        if (e instanceof ApiError && e.status === 409 && current) {
          this.conflict.set(current);
          return;
        }
        this.error.set(e instanceof ApiError ? (Object.values(e.errors).flat()[0] ?? e.title) : 'השמירה נכשלה.');
      },
    });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /** מוחק מאפיין שאף מוצר לא משתמש בו, אחרי אישור, וחוזר לרשימה. */
  protected async remove(): Promise<void> {
    const saved = this.saved();
    if (!saved || saved.productCount > 0) return;
    const sure = await this.confirmer.ask(`למחוק את המאפיין "${saved.name}"? הוא יוסר גם מכל הקטגוריות. אי אפשר לבטל.`,
      { confirmLabel: 'מחיקה', danger: true });
    if (!sure) return;
    this.saving.set(true);
    this.api.delete(saved.id, saved.rowVersion).subscribe({
      next: () => {
        this.saving.set(false);
        this.list?.reload();
        this.toast.show('המאפיין נמחק.');
        this.baseline.set(JSON.stringify(this.draft()));
        this.close();
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = e instanceof ApiError ? (e.body as { current?: AdminAttribute } | null)?.current : null;
        if (e instanceof ApiError && e.status === 409 && current) {
          // Nothing of hers to keep here: show the current attribute, and she decides again.
          this.adopt(current);
          this.error.set('המאפיין השתנה בינתיים במקום אחר. מוצגת הגרסה העדכנית; בדקו לפני שמוחקים.');
          return;
        }
        this.error.set(e instanceof ApiError ? (Object.values(e.errors).flat()[0] ?? e.title) : 'המחיקה נכשלה.');
      },
    });
  }

  /** סוגר וחוזר לרשימה (ה-Guard שואל על שינויים שלא נשמרו); בזמן שמירה לא נסגר, ואם נשארים — החלון נשאר פתוח. */
  protected close(): void {
    // While saving, closing would leave the save to finish on a closed panel (and a new attribute reopen it).
    if (this.closing || this.saving()) return;
    this.closing = true;
    void this.router.navigate(['..'], { relativeTo: this.route }).then((moved) => {
      if (moved) return;
      this.closing = false;
      this.show();
    });
  }

  /** הדפדפן סגר את החלון בעצמו: בזמן שמירה פותחים אותו שוב, אחרת חוזרים לרשימה דרך הכתובת. */
  protected onClosed(): void {
    if (this.saving()) this.show();
    else if (!this.closing) this.close();
  }

  /** פותח את החלון (גם מחדש, אחרי שהדפדפן סגר אותו והיציאה בוטלה). */
  private show(): void {
    const dialog = this.dialog()?.nativeElement;
    if (dialog && !dialog.open) dialog.showModal();
  }

  /** Escape סוגר דרך הכתובת (ושואל אם יש שינויים). */
  protected onCancel(event: Event): void {
    event.preventDefault();
    if (!this.saving()) this.close();
  }

  /** בדיקות לפני שליחה: שם, ערך אחד לפחות ברשימה, ובלי ערכים כפולים. */
  private check(d: AttributeDraft): string | null {
    if (!d.name.trim()) return 'חסר שם למאפיין.';
    if (!['Option', 'MultiOption'].includes(d.dataType)) return null;
    const labels = d.options.filter((o) => o.id !== null || o.label.trim()).map((o) => o.label.trim());
    if (!labels.length) return 'למאפיין מסוג בחירה מרשימה צריך לפחות ערך אחד.';
    if (labels.some((l) => !l)) return 'יש ערך בלי שם.';
    // Like the server: ignore case and character width (full-width letters).
    const lower = labels.map((l) => l.normalize('NFKC').toUpperCase());
    const twice = lower.findIndex((l, i) => lower.indexOf(l) !== i);
    return twice >= 0 ? `הערך "${labels[twice]}" מופיע פעמיים.` : null;
  }

  /** מכניס מאפיין מהשרת לטופס. */
  private adopt(attribute: AdminAttribute): void {
    const draft = toDraft(attribute);
    this.saved.set(attribute);
    this.draft.set(draft);
    this.baseline.set(JSON.stringify(draft));
    this.conflict.set(null);
  }

  /** מתחיל מאפיין חדש. */
  private startNew(): void {
    this.saved.set(null);
    const draft = emptyAttribute();
    this.draft.set(draft);
    this.baseline.set(JSON.stringify(draft));
  }
}
