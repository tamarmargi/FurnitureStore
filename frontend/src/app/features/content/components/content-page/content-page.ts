import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  RESPONSE_INIT,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Meta, Title } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, map, Observable, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { isSitePath, SITE_LINKS } from '../../../../core/layout/site-links';
import { TransferCache } from '../../../../core/transfer-cached';
import { ContentPage as ContentPageModel } from '../../../../models/site.model';
import { ContentApiService } from '../../../../services/content-api.service';
import { NotFoundPage } from '../../../errors/components/not-found-page/not-found-page';

type PageState =
  | { status: 'loading' }
  | { status: 'ready'; page: ContentPageModel }
  | { status: 'notFound' }
  | { status: 'error' };

/**
 * A content page, /page/{slug} (F24, F25, D35): about, terms, privacy, shipping and returns, accessibility. The HTML
 * was cleaned on the server (allowed tags only) and Angular cleans it again when it is inserted. A page that does not
 * exist, or that the owner has not written yet, answers 404; a page the server could not load answers 503.
 */
@Component({
  selector: 'app-content-page',
  imports: [RouterLink, NotFoundPage],
  templateUrl: './content-page.html',
  styleUrl: './content-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContentPage {
  private readonly api = inject(ContentApiService);
  private readonly transfer = inject(TransferCache);
  private readonly response = inject(RESPONSE_INIT, { optional: true });
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly router = inject(Router);

  protected readonly links = SITE_LINKS;
  protected readonly state = signal<PageState>({ status: 'loading' });

  /** טוען את העמוד בכל פעם שה-Slug בכתובת משתנה, וקובע את כותרת הלשונית ואת סטטוס התשובה בשרת. */
  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(
        map((params) => params.get('slug') ?? ''),
        switchMap((slug) => {
          this.state.set({ status: 'loading' });
          return this.load(slug);
        }),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((state) => this.show(state));
  }

  /** טוען עמוד אחד (דרך העמוד שהשרת כבר טען, בפעם הראשונה) ומתרגם שגיאה למצב "לא נמצא" או "שגיאה". */
  private load(slug: string): Observable<PageState> {
    return this.transfer.wrap(`page:${slug}`, this.api.getPage(slug)).pipe(
      map((page): PageState => ({ status: 'ready', page })),
      catchError((error: unknown) =>
        of<PageState>(
          error instanceof ApiError && error.status === 404
            ? { status: 'notFound' }
            : { status: 'error' },
        ),
      ),
    );
  }

  /**
   * מציג את המצב, וקובע כותרת, תיאור למנועי חיפוש וסטטוס (503 בשגיאה; 404 נקבע בעמוד "לא נמצא" עצמו).
   */
  private show(state: PageState): void {
    this.state.set(state);
    if (state.status === 'ready') {
      this.title.setTitle(`${state.page.seoTitle || state.page.title} · פיניש`);
      if (state.page.seoDescription) {
        this.meta.updateTag({ name: 'description', content: state.page.seoDescription });
      } else {
        this.meta.removeTag('name="description"');
      }
      return;
    }
    this.meta.removeTag('name="description"');
    if (state.status === 'notFound') {
      this.title.setTitle('העמוד לא נמצא · פיניש');
    } else if (state.status === 'error') {
      this.title.setTitle('שגיאה בטעינת העמוד · פיניש');
      if (this.response) this.response.status = 503;
    }
  }

  /**
   * קישור בתוך הטקסט של בעלת החנות לעמוד באתר נפתח בלי לטעון את האתר מחדש; קישור חיצוני, או לחיצה עם מקש
   * (לשונית חדשה), עובדים כרגיל.
   */
  protected onBodyClick(event: MouseEvent): void {
    const link = (event.target as Element | null)?.closest('a');
    const href = link?.getAttribute('href');
    if (!href || !isSitePath(href) || link?.target === '_blank') return;
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    void this.router.navigateByUrl(href);
  }
}
