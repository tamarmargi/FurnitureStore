import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  RESPONSE_INIT,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { SeoService } from '../../../../core/seo/seo.service';

/**
 * Any address without a page. On the server it answers 404 and the page is marked noindex, so search engines do not
 * index it. pageTitle is the tab title (a missing product says so).
 */
@Component({
  selector: 'app-not-found-page',
  imports: [RouterLink],
  templateUrl: './not-found-page.html',
  styleUrl: './not-found-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotFoundPage {
  protected readonly links = SITE_LINKS;
  /** The title; the router sets it to undefined when the route has no such data (input binding), hence the fallback. */
  readonly pageTitle = input<string | undefined>('העמוד לא נמצא');

  /** בשרת מחזיר סטטוס 404, ומסמן noindex עם כותרת העמוד, כדי שמנועי חיפוש לא יאנדקסו את הכתובת. */
  constructor() {
    const seo = inject(SeoService);
    effect(() => seo.noindex(this.pageTitle() || 'העמוד לא נמצא'));
    const response = inject(RESPONSE_INIT, { optional: true });
    if (response) {
      response.status = 404;
    }
  }
}
