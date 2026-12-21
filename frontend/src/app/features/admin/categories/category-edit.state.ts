import { computed, inject, Injectable, signal } from '@angular/core';
import { catchError, map, Observable, of, tap } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import {
  AdminCategory,
  CategoryAttributes,
  CategoryBinding,
  SaveCategoryRequest,
} from '../../../models/admin-category.model';
import { AdminCategoryNode } from '../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../services/admin-categories-api.service';

/** The tabs of the category form (as in the design). */
export type CategoryTab = 'details' | 'attributes' | 'images' | 'seo';

/** A server message on a field, for the summary at the top. */
export interface CategoryProblem {
  field: string;
  message: string;
}

/**
 * The category form's state (T-43, T-49 client, D36, D37, D62): the details draft and the category's own attribute
 * list, each saved with its own button but sharing the category's row version (each save returns the new one).
 * Unsaved changes in either part keep the leave guard asking. A 409 shows the current version and lets the admin
 * load it.
 */
@Injectable()
export class CategoryEditState {
  private readonly api = inject(AdminCategoriesApiService);

  readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  readonly saved = signal<AdminCategory | null>(null);
  readonly draft = signal<SaveCategoryRequest>(emptyCategory(null));
  private readonly baseline = signal(JSON.stringify(emptyCategory(null)));
  readonly tree = signal<AdminCategoryNode[]>([]);

  readonly inherited = signal<CategoryBinding[]>([]);
  readonly own = signal<CategoryBinding[]>([]);
  private readonly ownBaseline = signal('[]');
  readonly attributesStatus = signal<'idle' | 'loading' | 'ready' | 'error'>('idle');

  readonly saving = signal(false);
  readonly problems = signal<CategoryProblem[]>([]);
  readonly message = signal<string | null>(null);
  readonly conflict = signal<AdminCategory | null>(null);

  readonly id = computed(() => this.saved()?.id ?? null);
  readonly detailsDirty = computed(() => JSON.stringify(this.draft()) !== this.baseline());
  readonly attributesDirty = computed(() => JSON.stringify(this.own()) !== this.ownBaseline());
  readonly dirty = computed(() => this.detailsDirty() || this.attributesDirty());

  /** טוען קטגוריה קיימת (ועץ הקטגוריות, לבחירת אב). */
  load(id: number): Observable<void> {
    this.status.set('loading');
    this.loadTree();
    return this.api.get(id).pipe(
      tap((category) => {
        this.adopt(category);
        this.status.set('ready');
      }),
      map(() => undefined),
      catchError((error: unknown) => {
        this.status.set(error instanceof ApiError && error.status === 404 ? 'notFound' : 'error');
        return of(undefined);
      }),
    );
  }

  /** מתחיל קטגוריה חדשה תחת האב הנתון (או ראשית). */
  startNew(parentId: number | null): void {
    this.loadTree();
    this.saved.set(null);
    const empty = emptyCategory(parentId);
    this.draft.set(empty);
    this.baseline.set(JSON.stringify(empty));
    this.inherited.set([]);
    this.own.set([]);
    this.ownBaseline.set('[]');
    this.attributesStatus.set('idle');
    this.clearOutcome();
    this.status.set('ready');
  }

  /** משנה חלק מהפרטים. */
  patch(changes: Partial<SaveCategoryRequest>): void {
    this.draft.update((d) => ({ ...d, ...changes }));
  }

  /** שומר את הפרטים (יצירה או עדכון). מחזיר את הקטגוריה השמורה, או null כשהשמירה לא עברה. */
  save(): Observable<AdminCategory | null> {
    if (this.saving()) return of(null);
    const id = this.id();
    this.saving.set(true);
    this.clearOutcome();
    const request = this.draft();
    const call = id === null ? this.api.create(request) : this.api.update(id, request);
    return call.pipe(
      tap((category) => {
        this.saving.set(false);
        this.adopt(category);
        this.loadTree();
      }),
      catchError((error: unknown) => {
        this.saving.set(false);
        this.handleError(error);
        return of(null);
      }),
    );
  }

  /**
   * טוען את המאפיינים של הקטגוריה (מהאבות ושלה) — פעם אחת, כך שמעבר בין לשוניות לא מוחק שינויים שלא נשמרו
   * (force = לטעון שוב בכל מקרה).
   */
  loadAttributes(force = false): void {
    const id = this.id();
    const status = this.attributesStatus();
    if (id === null || status === 'loading' || (!force && status === 'ready')) return;
    this.attributesStatus.set('loading');
    this.api.attributes(id).subscribe({
      next: (attributes) => {
        this.adoptAttributes(attributes);
        this.attributesStatus.set('ready');
        this.checkCategoryVersion(attributes.rowVersion);
      },
      error: () => this.attributesStatus.set('error'),
    });
  }

  /** שומר את רשימת המאפיינים של הקטגוריה, עם ה-rowVersion של הקטגוריה. */
  saveAttributes(): Observable<boolean> {
    const id = this.id();
    const category = this.saved();
    if (id === null || !category || this.saving()) return of(false);
    this.saving.set(true);
    this.clearOutcome();
    const bindings = this.own().map(({ attributeId, isRequired, isFilter, usage, showInSpecs }) => ({
      attributeId,
      isRequired,
      isFilter,
      usage,
      showInSpecs,
    }));
    const sent = category.rowVersion;
    return this.api.saveAttributes(id, { bindings, rowVersion: sent }).pipe(
      map((attributes) => {
        this.saving.set(false);
        this.adoptAttributes(attributes);
        // Our own save moved the category to a new version: the details on screen are still that category.
        this.takeVersion(sent, attributes.rowVersion);
        return true;
      }),
      catchError((error: unknown) => {
        this.saving.set(false);
        const current = error instanceof ApiError ? (error.body as { current?: CategoryAttributes } | null)?.current : null;
        if (error instanceof ApiError && error.status === 409 && current) {
          this.message.set('הקטגוריה עודכנה בינתיים במקום אחר. נטענו המאפיינים העדכניים; השינויים שלך לא נשמרו.');
          this.adoptAttributes(current);
          this.checkCategoryVersion(current.rowVersion);
          return of(false);
        }
        this.handleError(error);
        return of(false);
      }),
    );
  }

  /** מחליף את הטיוטה בגרסה העדכנית (אחרי התנגשות), וטוען שוב גם את המאפיינים, שאולי הם מה שהשתנה. */
  loadCurrent(): void {
    const current = this.conflict();
    if (!current) return;
    this.adopt(current);
    if (this.attributesStatus() !== 'idle') this.loadAttributes(true);
  }

  /** קטגוריית אב שלא קיימת או שאי אפשר להוסיף תחתיה (מכתובת ישנה): קטגוריה חדשה הופכת לראשית. */
  dropParent(): void {
    this.draft.update((d) => ({ ...d, parentId: null }));
    this.baseline.set(JSON.stringify({ ...(JSON.parse(this.baseline()) as SaveCategoryRequest), parentId: null }));
  }

  /** הודעת השרת על שדה, או null. */
  problemFor(field: string): string | null {
    const wanted = field.toLowerCase();
    return this.problems().find((p) => p.field.replace(/^\$\./, '').toLowerCase() === wanted)?.message ?? null;
  }

  /** מנקה הודעות ושגיאות. */
  clearOutcome(): void {
    this.problems.set([]);
    this.message.set(null);
    this.conflict.set(null);
  }

  /** טוען את עץ הקטגוריות (לבחירת קטגוריית אב). */
  private loadTree(): void {
    this.api
      .tree()
      .pipe(catchError(() => of([])))
      .subscribe((tree) => this.tree.set(tree));
  }

  /** מכניס קטגוריה מהשרת לטופס; גרסה חדשה של הקטגוריה מעדכנת גם את ה-rowVersion של המאפיינים. */
  private adopt(category: AdminCategory): void {
    const request = toRequest(category);
    this.saved.set(category);
    this.draft.set(request);
    this.baseline.set(JSON.stringify(request));
    this.conflict.set(null);
  }

  /** מכניס את המאפיינים מהשרת (בלי לגעת בפרטים). */
  private adoptAttributes(attributes: CategoryAttributes): void {
    this.inherited.set(attributes.inherited);
    this.own.set(attributes.own);
    this.ownBaseline.set(JSON.stringify(attributes.own));
  }

  /**
   * אחרי שמירת מאפיינים שהצליחה: הגרסה שנשלחה הפכה לגרסה שחזרה, והפרטים במסך הם עדיין של הקטגוריה הזו. מעדכן
   * את ה-rowVersion בגרסה השמורה, בטיוטה ובנקודת ההשוואה, כך ששינויים בפרטים נשארים "לא שמורים" רק אם באמת יש כאלה.
   */
  private takeVersion(sent: string, received: string): void {
    const saved = this.saved();
    if (!saved || saved.rowVersion !== sent || sent === received) return;
    this.saved.set({ ...saved, rowVersion: received });
    this.draft.update((d) => ({ ...d, rowVersion: received }));
    this.baseline.set(JSON.stringify({ ...(JSON.parse(this.baseline()) as SaveCategoryRequest), rowVersion: received }));
  }

  /**
   * המאפיינים הגיעו עם גרסה אחרת של הקטגוריה ממה שבמסך: מישהו אחר שינה אותה. טוען את הקטגוריה — בלי שינויים שלא
   * נשמרו מחליף את הפרטים, ואם יש כאלה מציג התנגשות (כך שלא נשמר אף פעם פרט ישן עם גרסה חדשה).
   */
  private checkCategoryVersion(rowVersion: string): void {
    const saved = this.saved();
    if (!saved || saved.rowVersion === rowVersion) return;
    this.api.get(saved.id).subscribe({
      next: (current) => {
        if (this.detailsDirty()) this.conflict.set(current);
        else this.adopt(current);
      },
      error: () => this.message.set('הקטגוריה השתנתה במקום אחר. טענו את העמוד מחדש לפני שמירה.'),
    });
  }

  /** מתרגם שגיאה: התנגשות, הודעות לפי שדה, או הודעה כללית. */
  private handleError(error: unknown): void {
    if (!(error instanceof ApiError)) {
      this.message.set('השמירה נכשלה. נסו שוב.');
      return;
    }
    const current = (error.body as { current?: AdminCategory } | null)?.current;
    if (error.status === 409 && current) {
      this.conflict.set(current);
      return;
    }
    const problems = Object.entries(error.errors).flatMap(([field, messages]) =>
      messages.map((message) => ({ field, message })),
    );
    this.problems.set(problems);
    this.message.set(problems.length ? null : error.title);
  }
}

/** קטגוריה חדשה ריקה: מוצגת ובתפריט. */
export function emptyCategory(parentId: number | null): SaveCategoryRequest {
  return {
    parentId,
    name: '',
    slug: '',
    imageUrl: null,
    bannerUrl: null,
    topText: null,
    isVisible: true,
    showInMenu: true,
    sortOrder: null,
    seoTitle: null,
    seoDescription: null,
    rowVersion: null,
  };
}

/** בקשת השמירה מתוך הקטגוריה כפי שהשרת החזיר. הסדר לא נשלח (משתנה רק במסך העץ). */
export function toRequest(c: AdminCategory): SaveCategoryRequest {
  return {
    parentId: c.parentId,
    name: c.name,
    slug: c.slug,
    imageUrl: c.imageUrl,
    bannerUrl: c.bannerUrl,
    topText: c.topText,
    isVisible: c.isVisible,
    showInMenu: c.showInMenu,
    sortOrder: null,
    seoTitle: c.seoTitle,
    seoDescription: c.seoDescription,
    rowVersion: c.rowVersion,
  };
}
