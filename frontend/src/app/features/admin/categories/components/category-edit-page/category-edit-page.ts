import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { combineLatest, map, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { formatDateTime } from '../../../orders/order-labels';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { categoryOptions } from '../../../products/product-labels';
import { CategoryEditState, CategoryTab } from '../../category-edit.state';
import { MAX_CATEGORY_LEVEL, findNode, heightOf, subtreeIds } from '../categories-page/categories-page';
import { CategoryAttributesTab } from '../category-attributes-tab/category-attributes-tab';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** The image fields of a category: the tile on the home page and the banner on the category page. */
type ImageField = 'imageUrl' | 'bannerUrl';

/**
 * The category form, /admin/categories/new (?parent=) and /admin/categories/{id} (T-43, T-49 client, F27, D36, D62):
 * tabs as in the design — details (name, address, parent, shown on the site and in the menu, the top text), the
 * attributes (their own tab and save button), image and banner (upload or link), and SEO. Changing the address or the
 * parent keeps the old addresses as 301s. Leaving with unsaved changes asks first.
 */
@Component({
  selector: 'app-category-edit-page',
  imports: [RouterLink, CategoryAttributesTab],
  templateUrl: './category-edit-page.html',
  styleUrl: './category-edit-page.scss',
  providers: [CategoryEditState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoryEditPage implements HasUnsavedChanges {
  protected readonly state = inject(CategoryEditState);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);
  private readonly images = inject(AdminImagesApiService);
  private readonly categoriesApi = inject(AdminCategoriesApiService);
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly formatDateTime = formatDateTime;

  protected readonly tab = signal<CategoryTab>('details');
  protected readonly tabs = computed(() =>
    (
      [
        { key: 'details', label: 'פרטים' },
        { key: 'attributes', label: 'מאפיינים' },
        { key: 'images', label: 'תמונה ובאנר' },
        { key: 'seo', label: 'SEO' },
      ] as const
    ).filter((t) => t.key !== 'attributes' || this.state.id() !== null),
  );
  protected readonly uploading = signal<ImageField | null>(null);
  protected readonly uploadError = signal<string | null>(null);
  protected readonly suggesting = signal(false);
  /** מספר הבקשה האחרונה להצעת כתובת: תשובה לבקשה ישנה יותר נזרקת. */
  private slugRequest = 0;
  /** המנהלת הקלידה כתובת בעצמה. */
  private slugTyped = false;
  /** הכתובת הנוכחית מולאה מהצעה אוטומטית ולא נערכה מאז. */
  private slugFilledAutomatically = false;

  /**
   * The categories this one can move under: not itself or its subtree, and only where the category with all its
   * subcategories still fits within three levels (the server checks the same).
   */
  protected readonly parents = computed(() => {
    const tree = this.state.tree();
    const id = this.state.id();
    const self = id === null ? null : findNode(tree, id);
    const excluded = self ? subtreeIds(self) : new Set<number>();
    const height = self ? heightOf(self) : 1;
    return categoryOptions(tree).filter((c) => !excluded.has(c.id) && c.depth + 1 + height <= MAX_CATEGORY_LEVEL);
  });

  /** The site address the category will have. */
  protected readonly path = computed(() => {
    const d = this.state.draft();
    const parent = d.parentId === null ? null : findNode(this.state.tree(), d.parentId);
    return `/category/${parent ? parent.path + '/' : ''}${d.slug || '…'}`;
  });

  /** טוען את הקטגוריה (או מתחיל חדשה), ומזהיר לפני סגירת הלשונית עם שינויים שלא נשמרו. */
  constructor() {
    combineLatest([this.route.paramMap, this.route.queryParamMap])
      .pipe(
        map(([params, query]) => ({ id: params.get('id'), parent: Number(query.get('parent')) || null })),
        switchMap(({ id, parent }) => {
          if (id !== null && id !== 'new' && Number(id) === this.state.id()) return of(undefined);
          this.tab.set('details');
          this.resetSlugSuggestion();
          if (id === 'new' || id === null) {
            this.state.startNew(parent);
            return of(undefined);
          }
          return this.state.load(Number(id));
        }),
        takeUntilDestroyed(),
      )
      .subscribe();

    // A new category from an old link whose parent does not exist any more, or is at the deepest level: it becomes
    // a main category, and the select shows what will be sent.
    effect(() => {
      const parentId = this.state.draft().parentId;
      if (this.state.id() !== null || parentId === null || !this.state.tree().length) return;
      if (!this.parents().some((c) => c.id === parentId)) {
        this.state.dropParent();
        this.state.message.set('אי אפשר להוסיף קטגוריה תחת הקטגוריה שבקישור. היא תיווצר כקטגוריה ראשית; אפשר לבחור אב אחר.');
      }
    });

    const window = this.document.defaultView;
    const beforeUnload = (event: BeforeUnloadEvent) => {
      if (this.state.dirty()) event.preventDefault();
    };
    window?.addEventListener('beforeunload', beforeUnload);
    inject(DestroyRef).onDestroy(() => window?.removeEventListener('beforeunload', beforeUnload));
  }

  /** האם אפשר לצאת: בלי שינויים, או אחרי אישור שלא לשמור. */
  async canLeave(): Promise<boolean> {
    return !this.state.dirty()
      || (await this.confirmer.ask('יש שינויים שלא נשמרו. לצאת בלי לשמור?', { confirmLabel: 'יציאה בלי לשמור' }));
  }

  /** שומר את הפרטים; קטגוריה חדשה עוברת לכתובת שלה. */
  protected save(): void {
    const isNew = this.state.id() === null;
    this.state.save().subscribe((category) => {
      if (!category) {
        afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('.outcome')?.focus(), {
          injector: this.injector,
        });
        return;
      }
      this.toast.show(isNew ? 'הקטגוריה נוצרה. עכשיו אפשר להגדיר לה מאפיינים.' : 'הקטגוריה נשמרה.');
      if (isNew) void this.router.navigate(['/admin/categories', category.id], { replaceUrl: true });
    });
  }

  /** מקשי החיצים, Home ו-End עוברים בין הלשוניות (RTL: שמאלה = הבאה). */
  protected onTabKey(event: KeyboardEvent): void {
    const keys = this.tabs().map((t) => t.key);
    const index = keys.indexOf(this.tab());
    let next: CategoryTab;
    if (event.key === 'Home') next = keys[0];
    else if (event.key === 'End') next = keys[keys.length - 1];
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      next = keys[(index + (event.key === 'ArrowLeft' ? 1 : -1) + keys.length) % keys.length];
    } else return;
    event.preventDefault();
    this.tab.set(next);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`#ctab-${next}`)?.focus(), {
      injector: this.injector,
    });
  }

  /**
   * ממלא כתובת מוצעת מהשם, שעוד לא תפוסה אצל האב שנבחר. auto: אחרי שינוי השם או האב, רק כשהכתובת ריקה או שמולאה
   * אוטומטית ולא נערכה (גם כשהתשובה חוזרת), כדי לא לדרוס כתובת שהמנהלת הקלידה. רק התשובה לבקשה האחרונה נלקחת.
   */
  protected suggestSlug(auto = false): void {
    const d = this.state.draft();
    const name = d.name.trim();
    if (!name || (auto && !this.canAutoFillSlug())) return;
    const request = ++this.slugRequest;
    this.suggesting.set(true);
    this.categoriesApi.suggestSlug(name, d.parentId, this.state.id()).subscribe({
      next: (slug) => {
        if (request !== this.slugRequest) return;
        this.suggesting.set(false);
        if (auto && !this.canAutoFillSlug()) return;
        this.state.patch({ slug });
        this.slugFilledAutomatically = auto;
      },
      error: () => {
        if (request === this.slugRequest) this.suggesting.set(false);
      },
    });
  }

  /** בחירת אב; כתובת שמולאה אוטומטית מחושבת מחדש, כי מה שפנוי תלוי באב. */
  protected onParent(value: string): void {
    this.state.patch({ parentId: value ? +value : null });
    this.suggestSlug(true);
  }

  /** המנהלת מקלידה כתובת: מכאן ההצעה האוטומטית לא נוגעת בה. */
  protected onSlugTyping(): void {
    this.slugTyped = true;
    this.slugFilledAutomatically = false;
  }

  /** האם הצעה אוטומטית יכולה למלא את הכתובת: לא הוקלדה, והיא ריקה או שמולאה אוטומטית. */
  private canAutoFillSlug(): boolean {
    return !this.slugTyped && (!this.state.draft().slug || this.slugFilledAutomatically);
  }

  /** קטגוריה אחרת בטופס: מתחילים בלי מצב הצעה קודם, ותשובה שעוד בדרך נזרקת. */
  private resetSlugSuggestion(): void {
    this.slugRequest++;
    this.suggesting.set(false);
    this.slugTyped = false;
    this.slugFilledAutomatically = false;
  }

  /** כתובת באותיות קטנות ובלי רווחים, כמו שהשרת דורש. */
  protected onSlug(value: string): void {
    const slug = value.trim().toLowerCase().replace(/\s+/g, '-');
    this.state.patch({ slug });
    this.slugTyped = !!slug;
    this.slugFilledAutomatically = false;
  }

  /** טקסט משדה: ריק = null. */
  protected textOf(value: string): string | null {
    return value.trim() ? value : null;
  }

  /** מעלה תמונה אחת לשדה (תמונת אריח או באנר). */
  protected upload(field: ImageField, input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > 20 * 1024 * 1024) {
      this.uploadError.set(`הקובץ ${file.name} גדול מ-20MB.`);
      return;
    }
    this.uploading.set(field);
    this.uploadError.set(null);
    this.images.upload([file], 'categories').subscribe({
      next: ([image]) => {
        this.uploading.set(null);
        if (image) this.state.patch({ [field]: image.url });
      },
      error: (error: unknown) => {
        this.uploading.set(null);
        this.uploadError.set(
          error instanceof ApiError ? (Object.values(error.errors).flat()[0] ?? error.title) : 'ההעלאה נכשלה.',
        );
      },
    });
  }

  /** מסיר תמונה מהשדה. */
  protected clearImage(field: ImageField): void {
    this.state.patch({ [field]: null });
  }

  /** קובע קישור לתמונה (https או נתיב באתר). */
  protected setLink(field: ImageField, value: string): void {
    const url = value.trim();
    if (url && !/^https:\/\/|^\//.test(url)) {
      this.uploadError.set('הקישור חייב להתחיל ב-https:// או ב-/ (נתיב באתר).');
      return;
    }
    this.uploadError.set(null);
    this.state.patch({ [field]: url || null });
  }
}
