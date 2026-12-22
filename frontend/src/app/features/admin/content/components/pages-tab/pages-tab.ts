import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { contentPageLink } from '../../../../../core/layout/site-links';
import { AdminContentPageSummary } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { formatDateTime } from '../../../orders/order-labels';

/**
 * The content pages, /admin/content/pages (T-46 client, F28, D35, D64): the five fixed pages (about, terms, privacy,
 * shipping and returns, accessibility), each with whether it has content yet (an empty page is not shown on the
 * site) and when it was last changed. A page opens for editing at /admin/content/pages/{slug}.
 */
@Component({
  selector: 'app-pages-tab',
  imports: [RouterLink],
  templateUrl: './pages-tab.html',
  styleUrls: ['../../content-forms.scss', './pages-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PagesTab {
  private readonly api = inject(AdminContentApiService);
  protected readonly formatDateTime = formatDateTime;
  protected readonly pageLink = contentPageLink;
  protected readonly pages = signal<AdminContentPageSummary[] | null>(null);
  protected readonly failed = signal(false);

  /** טוען את רשימת העמודים. */
  constructor() {
    this.load();
  }

  /** טוען (או טוען שוב אחרי כישלון). */
  protected load(): void {
    this.failed.set(false);
    this.api.listPages().subscribe({
      next: (pages) => this.pages.set(pages),
      error: () => this.failed.set(true),
    });
  }
}
