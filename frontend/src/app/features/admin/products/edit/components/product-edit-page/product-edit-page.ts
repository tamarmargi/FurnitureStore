import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map, of, switchMap } from 'rxjs';
import { ToastService } from '../../../../../../core/toast/toast.service';
import { HasUnsavedChanges } from '../../../../../../shared/unsaved-changes.guard';
import { ProductHistoryEntry } from '../../../../../../models/admin-product-edit.model';
import { ProductStatusName } from '../../../../../../models/admin-product.model';
import { formatDateTime } from '../../../../orders/order-labels';
import { PRODUCT_STATUS_LABELS } from '../../../product-labels';
import { FormProblem, normalizeField, PRODUCT_TABS, ProductEditState, ProductTab } from '../../product-edit.state';
import { DeliveryTab } from '../delivery-tab/delivery-tab';
import { GeneralTab } from '../general-tab/general-tab';
import { HistoryTab } from '../history-tab/history-tab';
import { ImagesTab } from '../images-tab/images-tab';
import { PriceTab } from '../price-tab/price-tab';
import { RelatedTab } from '../related-tab/related-tab';
import { SeoTab } from '../seo-tab/seo-tab';
import { SpecsTab } from '../specs-tab/specs-tab';
import { ConfirmService } from '../../../../../../shared/confirm/confirm.service';

/**
 * The product edit form, /admin/products/new and /admin/products/{id} (T-42 client, F26, D39, D61): tabs as in the
 * spec, the whole form saved at once. A draft is saved as a draft or published (the server checks the fields a
 * published product needs and the summary at the top lists what to fix, each with its tab); a published product is
 * saved, hidden or shown. Duplicate makes a new draft; delete asks first, with the name. Leaving with unsaved changes
 * asks first, also when closing the tab. When someone else saved first (409) the admin's changes stay and she picks
 * between loading the current version and keeping hers.
 */
@Component({
  selector: 'app-product-edit-page',
  imports: [RouterLink, GeneralTab, PriceTab, ImagesTab, SpecsTab, DeliveryTab, RelatedTab, SeoTab, HistoryTab],
  templateUrl: './product-edit-page.html',
  styleUrl: './product-edit-page.scss',
  providers: [ProductEditState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductEditPage implements HasUnsavedChanges {
  protected readonly state = inject(ProductEditState);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly injector = inject(Injector);
  private readonly deleteDialog = viewChild<ElementRef<HTMLDialogElement>>('deleteDialog');
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly tabs = computed(() =>
    PRODUCT_TABS.filter((t) => t.key !== 'history' || this.state.id() !== null),
  );
  protected readonly tab = signal<ProductTab>('general');
  protected readonly statusLabels = PRODUCT_STATUS_LABELS;
  protected readonly formatDateTime = formatDateTime;
  protected readonly deleting = signal(false);
  /** The admin already agreed to leave without saving (duplicate): the leave guard does not ask again. */
  private leaveConfirmed = false;
  /** Changes after every save, so the history tab loads again. */
  protected readonly savedVersion = computed(() => this.state.saved()?.rowVersion ?? '');
  /** The problems per tab, for a mark on the tab. */
  protected readonly problemTabs = computed(() => new Set(this.state.problems().map((p) => p.tab)));

  /** טוען את המוצר (או מתחיל מוצר חדש) לפי הכתובת, ומזהיר לפני סגירת הלשונית עם שינויים שלא נשמרו. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => params.get('id')),
        switchMap((id) => {
          // The address moved to the new product's id after its first save: it is already on screen.
          if (id !== null && id !== 'new' && Number(id) === this.state.id()) return of(undefined);
          this.tab.set('general');
          if (id === 'new' || id === null) {
            this.state.startNew();
            return this.state.loadFields();
          }
          return this.state.load(Number(id)).pipe(switchMap(() => this.state.loadFields()));
        }),
        takeUntilDestroyed(),
      )
      .subscribe();

    const window = this.document.defaultView;
    const beforeUnload = (event: BeforeUnloadEvent) => {
      if (this.state.dirty()) event.preventDefault();
    };
    window?.addEventListener('beforeunload', beforeUnload);
    inject(DestroyRef).onDestroy(() => window?.removeEventListener('beforeunload', beforeUnload));
  }

  /** האם אפשר לצאת: בלי שינויים, או אחרי אישור שלא לשמור. */
  async canLeave(): Promise<boolean> {
    if (this.leaveConfirmed) {
      this.leaveConfirmed = false;
      return true;
    }
    return !this.state.dirty()
      || (await this.confirmer.ask('יש שינויים שלא נשמרו. לצאת בלי לשמור?', { confirmLabel: 'יציאה בלי לשמור' }));
  }

  /** שומר, עם סטטוס חדש אם ניתן; מוצר חדש עובר לכתובת שלו אחרי השמירה הראשונה. */
  protected save(status?: ProductStatusName): void {
    const isNew = this.state.id() === null;
    this.state.save(status).subscribe((product) => {
      if (!product) {
        this.focusSummary();
        return;
      }
      this.toast.show(
        status === 'Published' ? 'המוצר פורסם.' : status === 'Hidden' ? 'המוצר הוסתר מהאתר.' : 'המוצר נשמר.',
      );
      if (isNew) void this.router.navigate(['/admin/products', product.id], { replaceUrl: true });
    });
  }

  /** עובר ללשונית של בעיה מהסיכום ומעביר את הפוקוס לשדה שלה (או לשדה המסומן הראשון בלשונית). */
  protected goToProblem(problem: FormProblem): void {
    this.tab.set(problem.tab);
    const field = normalizeField(problem.field).replace(/"/g, '');
    afterNextRender(
      () => {
        const panel = this.host.nativeElement.querySelector<HTMLElement>('.tab-panel');
        (
          panel?.querySelector<HTMLElement>(`[data-field="${field}"]`) ??
          panel?.querySelector<HTMLElement>('[aria-invalid="true"]')
        )?.focus();
      },
      { injector: this.injector },
    );
  }

  /** מקשי החיצים עוברים בין הלשוניות (תבנית tabs של WAI-ARIA). */
  protected onTabKey(event: KeyboardEvent): void {
    const keys = this.tabs().map((t) => t.key);
    const index = keys.indexOf(this.tab());
    let next: ProductTab;
    if (event.key === 'Home') next = keys[0];
    else if (event.key === 'End') next = keys[keys.length - 1];
    // RTL: the left arrow moves forward.
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      next = keys[(index + (event.key === 'ArrowLeft' ? 1 : -1) + keys.length) % keys.length];
    } else return;
    event.preventDefault();
    this.tab.set(next);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`#tab-${next}`)?.focus(), {
      injector: this.injector,
    });
  }

  /**
   * משכפל לטיוטה חדשה ופותח אותה. שינויים שלא נשמרו — שואל פעם אחת לפני השכפול, וה-Guard לא שואל שוב במעבר לעותק.
   */
  protected async duplicate(): Promise<void> {
    if (!(await this.canLeave())) return;
    this.state.duplicate().subscribe((copy) => {
      if (!copy) return;
      this.toast.show('נוצר עותק כטיוטה.');
      this.leaveConfirmed = this.state.dirty();
      void this.router.navigate(['/admin/products', copy.id]);
    });
  }

  /** פותח את חלון אישור המחיקה. */
  protected askDelete(): void {
    this.deleteDialog()?.nativeElement.showModal();
  }

  /** סוגר את חלון המחיקה (לא בזמן שהמחיקה רצה). */
  protected closeDelete(): void {
    if (!this.deleting()) this.deleteDialog()?.nativeElement.close();
  }

  /** Escape בזמן המחיקה לא סוגר את החלון. */
  protected onDeleteCancel(event: Event): void {
    if (this.deleting()) event.preventDefault();
  }

  /** מוחק את המוצר וחוזר לרשימה. */
  protected confirmDelete(): void {
    this.deleting.set(true);
    this.state.delete().subscribe((deleted) => {
      this.deleting.set(false);
      this.closeDelete();
      if (!deleted) return;
      this.toast.show('המוצר נמחק.');
      this.state.startNew();
      void this.router.navigate(['/admin/products']);
    });
  }

  /** משחזר גרסה מהיומן, אחרי אישור. */
  protected async restore(entry: ProductHistoryEntry): Promise<void> {
    const unsaved = this.state.dirty() ? ' השינויים שלא נשמרו יאבדו.' : '';
    const sure = await this.confirmer.ask(`לשחזר את הגרסה מ-${formatDateTime(entry.changedAt)}? המלאי והסטטוס לא ישתנו.${unsaved}`,
      { confirmLabel: 'שחזור' });
    if (!sure) {
      return;
    }
    this.state.restore(entry.id).subscribe((product) => {
      if (product) this.toast.show('הגרסה שוחזרה.');
      else this.focusSummary();
    });
  }

  /** מעביר את הפוקוס להודעות שבראש הטופס אחרי שמירה שנכשלה. */
  private focusSummary(): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('.outcome')?.focus(), {
      injector: this.injector,
    });
  }
}
