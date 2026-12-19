import { ChangeDetectionStrategy, Component, inject, RESPONSE_INIT } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';

/** Any address without a page. On the server it answers 404, so search engines do not index it. */
@Component({
  selector: 'app-not-found-page',
  imports: [RouterLink],
  templateUrl: './not-found-page.html',
  styleUrl: './not-found-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotFoundPage {
  protected readonly links = SITE_LINKS;

  /** בשרת מחזיר סטטוס 404, כדי שמנועי חיפוש לא יאנדקסו את הכתובת. */
  constructor() {
    const response = inject(RESPONSE_INIT, { optional: true });
    if (response) {
      response.status = 404;
    }
  }
}
