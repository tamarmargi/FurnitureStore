import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { contentPageLink } from '../../../../../core/layout/site-links';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminContentPage } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { formatDateTime } from '../../../orders/order-labels';
import { conflictCurrent, DraftForm, errorMessage, orNull } from '../../../admin-forms';
import { RichTextEditor } from '../rich-text-editor/rich-text-editor';

/** The page in the form. */
export interface PageDraft {
  title: string;
  html: string;
  seoTitle: string;
  seoDescription: string;
}

/** הטופס מתוך העמוד כפי שהשרת החזיר. */
export function toPageDraft(p: AdminContentPage): PageDraft {
  return { title: p.title, html: p.html, seoTitle: p.seoTitle ?? '', seoDescription: p.seoDescription ?? '' };
}

/**
 * A content page for editing, /admin/content/pages/{slug} (T-46 client, F28, D35, D64): the title, the text in a
 * simple editor with a toolbar (she never sees HTML), and the title and description for Google. The server keeps
 * only the allowed formatting; a page left empty is hidden from the site. A 409 keeps her changes and offers loading
 * the current version; leaving with unsaved changes asks first.
 */
@Component({
  selector: 'app-page-edit',
  imports: [RouterLink, RichTextEditor],
  templateUrl: './page-edit.html',
  styleUrls: ['../../content-forms.scss', './page-edit.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PageEdit implements HasUnsavedChanges {
  private readonly api = inject(AdminContentApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);
  protected readonly formatDateTime = formatDateTime;
  protected readonly pageLink = contentPageLink;

  protected readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  protected readonly saved = signal<AdminContentPage | null>(null);
  protected readonly form = new DraftForm<PageDraft>({ title: '', html: '', seoTitle: '', seoDescription: '' });
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conflict = signal<AdminContentPage | null>(null);

  /** טוען את העמוד לפי הכתובת. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => params.get('slug') ?? ''),
        switchMap((slug) => {
          this.status.set('loading');
          this.error.set(null);
          return this.api.getPage(slug).pipe(
            map((page) => ({ page, failed: null as number | null })),
            catchError((e: unknown) => of({ page: null, failed: e instanceof ApiError ? e.status : 0 })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ page, failed }) => {
        if (page) {
          this.adopt(page);
          this.status.set('ready');
        } else this.status.set(failed === 404 ? 'notFound' : 'error');
      });
  }

  /** האם אפשר לצאת (Guard היציאה). */
  canLeave(): Promise<boolean> {
    return this.form.canLeave();
  }

  /** טוען שוב אחרי כישלון. */
  protected retry(): void {
    const saved = this.saved();
    const slug = saved?.slug ?? this.route.snapshot.paramMap.get('slug') ?? '';
    this.status.set('loading');
    this.api.getPage(slug).subscribe({
      next: (page) => {
        this.adopt(page);
        this.status.set('ready');
      },
      error: (e: unknown) => this.status.set(e instanceof ApiError && e.status === 404 ? 'notFound' : 'error'),
    });
  }

  /** שומר את העמוד; בהתנגשות השינויים נשארים במסך. */
  protected save(): void {
    const saved = this.saved();
    if (!saved) return;
    const d = this.form.draft();
    if (!d.title.trim()) {
      this.error.set('חסרה כותרת.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api
      .updatePage(saved.slug, {
        title: d.title.trim(),
        html: d.html,
        seoTitle: orNull(d.seoTitle),
        seoDescription: orNull(d.seoDescription),
        rowVersion: saved.rowVersion,
      })
      .subscribe({
        next: (page) => {
          this.saving.set(false);
          this.adopt(page);
          this.toast.show(page.html ? 'העמוד נשמר.' : 'העמוד נשמר. הוא ריק, ולכן לא מוצג באתר.');
        },
        error: (e: unknown) => {
          this.saving.set(false);
          const current = conflictCurrent<AdminContentPage>(e);
          if (current) this.conflict.set(current);
          else this.error.set(errorMessage(e, 'השמירה נכשלה.'));
        },
      });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /** מכניס את העמוד מהשרת לטופס. */
  private adopt(page: AdminContentPage): void {
    this.saved.set(page);
    this.form.reset(toPageDraft(page));
    this.conflict.set(null);
  }
}
