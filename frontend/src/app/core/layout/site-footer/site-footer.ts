import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CategoryNode } from '../../../models/category.model';
import { SiteInfo } from '../../../models/site.model';
import { Icon } from '../../../shared/components/icon/icon';
import { categoryLink, contentPageLink, SITE_LINKS, telLink } from '../site-links';

/** Who built the site: shown in the footer's credit with a link to write to her (D77). */
export const DEVELOPER_EMAIL = 'tamar48719@gmail.com';

/**
 * The footer on every page: the full logo with the slogan, the collection (top menu categories), the content pages that
 * have content (D73), and the showroom details from the store settings (F23, F28). Details the owner has not filled yet are not shown.
 */
@Component({
  selector: 'app-site-footer',
  imports: [RouterLink, Icon],
  templateUrl: './site-footer.html',
  styleUrl: './site-footer.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SiteFooter {
  readonly storeName = input.required<string>();
  readonly site = input<SiteInfo | null>(null);
  readonly menu = input<CategoryNode[]>([]);

  protected readonly links = SITE_LINKS;
  /** Only the content pages that have content (D73), with the titles the owner set. */
  protected readonly pages = computed(() => this.site()?.pages ?? []);
  protected readonly categoryLink = categoryLink;
  protected readonly contentPageLink = contentPageLink;
  protected readonly year = new Date().getFullYear();
  /** The site's developer, credited on the last line (D77). */
  protected readonly developerEmail = DEVELOPER_EMAIL;
  protected readonly phoneLink = computed(() => {
    const phone = this.site()?.phone;
    return phone ? telLink(phone) : '';
  });
}
