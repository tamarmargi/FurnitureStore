import { computed, inject, Injectable, signal } from '@angular/core';
import { catchError, map, Observable, of, tap } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import {
  AdminProduct,
  ProductFormAttribute,
  SaveProductRequest,
} from '../../../../models/admin-product-edit.model';
import { ProductStatusName } from '../../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../../services/admin-categories-api.service';
import { CategoryOption, categoryOptions } from '../product-labels';
import { AdminProductEditApiService } from '../../../../services/admin-product-edit-api.service';

/** The tabs of the form, in the spec's order (F26). */
export type ProductTab = 'general' | 'price' | 'images' | 'specs' | 'delivery' | 'related' | 'seo' | 'history';

export const PRODUCT_TABS: readonly { key: ProductTab; label: string }[] = [
  { key: 'general', label: 'פרטים כלליים' },
  { key: 'price', label: 'מחיר ווריאציות' },
  { key: 'images', label: 'תמונות' },
  { key: 'specs', label: 'מפרט ומידות' },
  { key: 'delivery', label: 'אספקה והובלה' },
  { key: 'related', label: 'משלימים' },
  { key: 'seo', label: 'SEO' },
  { key: 'history', label: 'היסטוריה' },
];

/** A server message with the tab of its field, for the error summary at the top of the form. */
export interface FormProblem {
  field: string;
  message: string;
  tab: ProductTab;
}

type LoadStatus = 'loading' | 'ready' | 'notFound' | 'error';

/**
 * The product edit form's state (T-42 client, F26, D39, D61): the draft being edited (the save request itself),
 * the version it was loaded from (to tell unsaved changes and to send its row versions), the dynamic fields of the
 * product's categories, and the outcome of the last save. A save sends the whole form; when someone else saved the
 * product first (409) the admin's changes stay on screen with the current version beside them, and she chooses
 * between loading the current version and saving hers over it.
 */
@Injectable()
export class ProductEditState {
  private readonly api = inject(AdminProductEditApiService);
  private readonly categoriesApi = inject(AdminCategoriesApiService);

  readonly status = signal<LoadStatus>('loading');
  /** The version on the server the draft started from (null for a new product). */
  readonly saved = signal<AdminProduct | null>(null);
  readonly draft = signal<SaveProductRequest>(emptyProduct());
  /** The draft as it was loaded or last saved, to tell unsaved changes. */
  private readonly baseline = signal(JSON.stringify(emptyProduct()));
  readonly fields = signal<ProductFormAttribute[]>([]);
  readonly fieldsFor = signal('');
  readonly saving = signal(false);
  readonly problems = signal<FormProblem[]>([]);
  readonly message = signal<string | null>(null);
  /** The version someone else saved while the admin was editing (409). */
  readonly conflict = signal<AdminProduct | null>(null);

  readonly id = computed(() => this.saved()?.id ?? null);
  readonly dirty = computed(() => JSON.stringify(this.draft()) !== this.baseline());
  /** The attributes the product's variants and price options use (a hidden one stays while it is used, D37). */
  private readonly usedAttributeIds = computed(() => {
    const d = this.draft();
    return new Set([
      ...d.variants.flatMap((v) => v.options.map((o) => o.attributeId)),
      ...d.priceOptions.map((p) => p.attributeId),
    ]);
  });
  readonly variantAttributes = computed(() =>
    this.fields().filter((f) => f.usage === 'Variant' && (f.isActive || this.usedAttributeIds().has(f.attributeId))),
  );
  readonly priceOptionAttributes = computed(() =>
    this.fields().filter((f) => f.usage === 'PriceOption' && (f.isActive || this.usedAttributeIds().has(f.attributeId))),
  );
  /** The category tree for the general tab, loaded once while the form is open (null when it could not load). */
  readonly categories = signal<CategoryOption[] | null>([]);
  private categoriesLoaded = false;
  /** Names of related products, by id, kept while the form is open. */
  readonly relatedNames = signal<Record<number, string>>({});
  readonly infoAttributes = computed(() => this.fields().filter((f) => f.usage === 'Info'));

  /** טוען את עץ הקטגוריות פעם אחת לכל פתיחה של הטופס. */
  loadCategories(): void {
    if (this.categoriesLoaded) return;
    this.categoriesLoaded = true;
    this.categoriesApi
      .tree()
      .pipe(
        map(categoryOptions),
        catchError(() => {
          this.categoriesLoaded = false;
          return of(null);
        }),
      )
      .subscribe((options) => this.categories.set(options));
  }

  /** טוען מוצר קיים לעריכה. */
  load(id: number): Observable<void> {
    this.status.set('loading');
    return this.api.get(id).pipe(
      tap((product) => {
        this.adopt(product);
        this.status.set('ready');
      }),
      map(() => undefined),
      catchError((error: unknown) => {
        this.status.set(error instanceof ApiError && error.status === 404 ? 'notFound' : 'error');
        return of(undefined);
      }),
    );
  }

  /** מתחיל מוצר חדש, ריק (טיוטה). */
  startNew(): void {
    this.saved.set(null);
    this.draft.set(emptyProduct());
    this.baseline.set(JSON.stringify(emptyProduct()));
    this.fields.set([]);
    this.fieldsFor.set('');
    this.clearOutcome();
    this.status.set('ready');
  }

  /** משנה חלק מהטיוטה. */
  patch(changes: Partial<SaveProductRequest>): void {
    this.draft.update((d) => ({ ...d, ...changes }));
  }

  /** טוען את שדות הטופס לפי הקטגוריות (הראשית קודם), אם השתנו מאז הטעינה הקודמת. */
  loadFields(): Observable<void> {
    const d = this.draft();
    const ids = [d.primaryCategoryId, ...d.categoryIds.filter((c) => c !== d.primaryCategoryId)].filter(
      (c): c is number => !!c,
    );
    const key = ids.join(',');
    if (key === this.fieldsFor()) return of(undefined);
    this.fieldsFor.set(key);
    if (!ids.length) {
      this.fields.set([]);
      return of(undefined);
    }
    return this.api.formFields(ids).pipe(
      tap((fields) => {
        if (this.fieldsFor() === key) this.fields.set(fields);
      }),
      map(() => undefined),
      catchError(() => {
        this.fieldsFor.set('');
        this.message.set('לא הצלחנו לטעון את המאפיינים של הקטגוריות. נסו לשמור שוב בעוד רגע.');
        return of(undefined);
      }),
    );
  }

  /**
   * שומר את כל הטופס, עם סטטוס חדש אם ניתן (טיוטה / פרסום / הסתרה). מחזיר את המוצר השמור, או null כשהשמירה לא עברה
   * (ההודעות כבר במסך).
   */
  save(status?: ProductStatusName): Observable<AdminProduct | null> {
    if (this.saving()) return of(null);
    const draft = this.draft();
    const request: SaveProductRequest = {
      ...draft,
      variants: this.rowSkuFollowsProduct()
        ? draft.variants.map((v) => ({ ...v, sku: draft.sku.trim() || null }))
        : draft.variants,
      status: status ?? draft.status,
      primaryCategoryId: draft.primaryCategoryId || null,
    };
    const id = this.id();
    this.saving.set(true);
    this.clearOutcome();
    const call = id === null ? this.api.create(request) : this.api.update(id, request);
    return call.pipe(
      tap((product) => {
        this.saving.set(false);
        this.adopt(product);
      }),
      catchError((error: unknown) => {
        this.saving.set(false);
        this.handleError(error);
        return of(null);
      }),
    );
  }

  /** מחליף את הטיוטה בגרסה העדכנית מהשרת (השינויים שלא נשמרו הולכים לאיבוד). */
  loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /**
   * ממשיך עם השינויים שלי מעל הגרסה העדכנית: לוקח ממנה את ה-rowVersion של המוצר ושל כל וריאציה. מלאי של וריאציה
   * שלא שיניתי נלקח מהגרסה העדכנית, כדי לא לדרוס מלאי שירד בהזמנה; מלאי ששיניתי נשאר שלי.
   */
  keepMine(): void {
    const current = this.conflict();
    const loaded = this.saved();
    if (!current) return;
    const loadedStock = new Map((loaded?.variants ?? []).map((v) => [v.id, v.stock]));
    const currentVariants = new Map(current.variants.map((v) => [v.id, v]));
    const mine = new Set(this.draft().variants.map((v) => v.id));
    const loadedIds = new Set((loaded?.variants ?? []).map((v) => v.id));
    const addedMeanwhile = current.variants.filter((v) => !mine.has(v.id) && !loadedIds.has(v.id)).length;
    this.draft.update((d) => ({
      ...d,
      // A status I did not change follows the current version (someone may have hidden or published it).
      status: d.status === loaded?.status ? current.status : d.status,
      rowVersion: current.rowVersion,
      variants: d.variants.map((v) => {
        const now = v.id !== null ? currentVariants.get(v.id) : undefined;
        if (!now) return { ...v, id: null, rowVersion: null };
        const untouched = loadedStock.get(v.id) === v.stock;
        return { ...v, rowVersion: now.rowVersion, stock: untouched ? now.stock : v.stock };
      }),
    }));
    this.saved.set(current);
    this.conflict.set(null);
    this.message.set(
      'השינויים שלך נשארו. בשמירה הבאה הם יחליפו את הגרסה העדכנית.' +
        (addedMeanwhile ? ` ${addedMeanwhile} וריאציות שנוספו בינתיים יוסרו בשמירה.` : ''),
    );
  }

  /** מוחק את המוצר לצמיתות. */
  delete(): Observable<boolean> {
    const product = this.saved();
    if (!product) return of(false);
    return this.api.delete(product.id, product.rowVersion).pipe(
      map(() => true),
      catchError((error: unknown) => {
        this.handleError(error);
        return of(false);
      }),
    );
  }

  /** משכפל לטיוטה חדשה ומחזיר אותה. */
  duplicate(): Observable<AdminProduct | null> {
    const id = this.id();
    if (id === null) return of(null);
    return this.api.duplicate(id).pipe(
      catchError((error: unknown) => {
        this.message.set(error instanceof ApiError ? error.title : 'השכפול נכשל. נסו שוב.');
        return of(null);
      }),
    );
  }

  /** משחזר גרסה מהיומן; המוצר המשוחזר נכנס לטופס. */
  restore(entryId: number): Observable<AdminProduct | null> {
    const product = this.saved();
    if (!product) return of(null);
    this.clearOutcome();
    return this.api.restore(product.id, entryId, product.rowVersion).pipe(
      tap((restored) => this.adopt(restored)),
      catchError((error: unknown) => {
        this.handleError(error);
        return of(null);
      }),
    );
  }

  /**
   * שורת המחיר היחידה (בלי ערכי וריאציה) לוקחת את המק"ט הכללי של המוצר, שנשלח בשמירה: כשהמק"ט שלה ריק, שווה למק"ט
   * הכללי, או שווה למק"ט הכללי השמור (כלומר היא הלכה אחריו עד עכשיו). מק"ט שונה שנשמר קודם נשאר שלה, עם שדה משלו,
   * כדי ששמירה לא תחליף אותו בשקט. נקבע לפי הנתונים, לא לפי מאפייני הקטגוריה שנטענים בנפרד.
   */
  rowSkuFollowsProduct(): boolean {
    const d = this.draft();
    if (d.variants.length !== 1 || d.variants[0].options.length) return d.variants.length === 0;
    const own = normalizeSku(d.variants[0].sku);
    return !own || own === normalizeSku(d.sku) || own === normalizeSku(this.saved()?.sku);
  }

  /** הודעת השרת על שדה מסוים (למשל "Name" או "Variants[0].Price"), או null. */
  problemFor(field: string): string | null {
    const wanted = normalizeField(field);
    return this.problems().find((p) => normalizeField(p.field) === wanted)?.message ?? null;
  }

  /** הודעת השרת על פריט ברשימה או על אחד השדות שלו (למשל "Variants[2]" מכסה גם "Variants[2].Options"). */
  problemIn(prefix: string): string | null {
    const wanted = normalizeField(prefix);
    return (
      this.problems().find((p) => {
        const field = normalizeField(p.field);
        return field === wanted || field.startsWith(wanted + '.') || field.startsWith(wanted + '[');
      })?.message ?? null
    );
  }

  /** מנקה הודעות, שגיאות והתנגשות קודמות. */
  clearOutcome(): void {
    this.problems.set([]);
    this.message.set(null);
    this.conflict.set(null);
  }

  /** מכניס מוצר מהשרת לטופס, כגרסה שממנה עורכים. */
  private adopt(product: AdminProduct): void {
    const request = toRequest(product);
    this.saved.set(product);
    this.draft.set(request);
    this.baseline.set(JSON.stringify(request));
    this.conflict.set(null);
  }

  /** מתרגם תשובת שגיאה: התנגשות, שגיאות לפי שדה (עם הלשונית שלהן), או הודעה כללית. */
  private handleError(error: unknown): void {
    if (!(error instanceof ApiError)) {
      this.message.set('השמירה נכשלה. נסו שוב.');
      return;
    }
    const current = (error.body as { current?: AdminProduct } | null)?.current;
    if (error.status === 409 && current) {
      this.conflict.set(current);
      return;
    }
    // When the row's SKU is the product SKU, an error on it belongs to the product SKU field (once).
    const rowIsProduct = this.rowSkuFollowsProduct();
    const problems = Object.entries(error.errors)
      .flatMap(([field, messages]) =>
        messages.map((message) => {
          const own = rowIsProduct && normalizeField(field) === 'variants[0].sku' ? 'Sku' : field;
          return { field: own, message, tab: tabOf(own) };
        }),
      )
      .filter((p, i, all) => all.findIndex((q) => normalizeField(q.field) === normalizeField(p.field) && q.message === p.message) === i);
    this.problems.set(problems);
    this.message.set(problems.length ? null : error.title);
  }
}

/** הלשונית של שדה לפי השם שהשרת החזיר (למשל "Variants[2].Price" → מחיר ווריאציות). */
export function tabOf(field: string): ProductTab {
  const name = field.replace(/^\$\./, '').split(/[.[]/)[0].toLowerCase();
  if (['variants', 'priceoptions', 'addons'].includes(name)) return 'price';
  if (name === 'images' || name === 'videourl') return 'images';
  if (['attributes', 'width', 'depth', 'height', 'warrantyyears', 'careinstructions'].includes(name)) return 'specs';
  if (['deliveryfee', 'leadtimemindays', 'leadtimemaxdays'].includes(name)) return 'delivery';
  if (name === 'related') return 'related';
  if (['seotitle', 'seodescription', 'slug'].includes(name)) return 'seo';
  return 'general';
}

/** מוצר חדש ריק: טיוטה למכירה, הובלה 0, בלי וריאציות. */
export function emptyProduct(): SaveProductRequest {
  return {
    name: '',
    sku: '',
    slug: '',
    shortLine: null,
    description: null,
    careInstructions: null,
    brandId: null,
    categoryIds: [],
    primaryCategoryId: null,
    saleType: 'Purchase',
    status: 'Draft',
    labels: [],
    warrantyYears: null,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
    width: null,
    depth: null,
    height: null,
    deliveryFee: 0,
    videoUrl: null,
    seoTitle: null,
    seoDescription: null,
    variants: [],
    priceOptions: [],
    addons: [],
    attributes: [],
    images: [],
    related: [],
    rowVersion: null,
  };
}

/** בקשת השמירה מתוך המוצר כפי שהשרת החזיר (אותן רשימות, בלי שדות התצוגה). */
export function toRequest(p: AdminProduct): SaveProductRequest {
  const { id: _id, sitePath: _s, createdAt: _c, updatedAt: _u, updatedBy: _b, ...rest } = p;
  return { ...rest };
}

/** שם שדה להשוואה: בלי "$." בהתחלה ובלי הבדל בין אותיות גדולות לקטנות. */
export function normalizeField(field: string): string {
  return field.replace(/^\$\./, '').toLowerCase();
}

/** מק"ט להשוואה: בלי רווחים מסביב ובלי הבדל בין אותיות גדולות לקטנות, כמו בשרת. */
export function normalizeSku(sku: string | null | undefined): string {
  return (sku ?? '').trim().toUpperCase();
}

/** מספר משדה קלט, או null כשהשדה ריק או לא מספר. */
export function numberOf(value: string): number | null {
  if (value.trim() === '') return null;
  const n = Number(value);
  return Number.isFinite(n) ? n : null;
}

/** מספר שלם משדה קלט, או null. */
export function intOf(value: string): number | null {
  const n = numberOf(value);
  return n === null ? null : Math.trunc(n);
}

/** טקסט משדה קלט: ריק (או רק רווחים) = null. */
export function textOf(value: string): string | null {
  return value.trim() ? value : null;
}
