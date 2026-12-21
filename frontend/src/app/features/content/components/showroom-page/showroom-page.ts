import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { LayoutState } from '../../../../core/layout/layout.state';
import { mapsLink, SITE_LINKS, telLink, wazeLink } from '../../../../core/layout/site-links';
import { LOGO, SeoService } from '../../../../core/seo/seo.service';
import { SITE_ORIGIN } from '../../../../core/seo/site-origin';
import { storeJsonLd } from '../../../../core/seo/structured-data';
import { srcsetOf } from '../../../../shared/image';
import { Icon } from '../../../../shared/components/icon/icon';

/**
 * The showroom page, /store (F23): the address, opening hours and phone from the store details, the showroom photos,
 * and buttons for Waze, Google Maps and calling. Visitors come without an appointment, so there is no booking form.
 * A detail the owner has not filled yet is simply left out. Search engines get the store as a local business (D57).
 */
@Component({
  selector: 'app-showroom-page',
  imports: [Icon],
  templateUrl: './showroom-page.html',
  styleUrl: './showroom-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShowroomPage {
  protected readonly site = inject(LayoutState).site;
  protected readonly srcsetOf = srcsetOf;

  protected readonly address = computed(() => this.site()?.address.trim() ?? '');
  protected readonly phone = computed(() => this.site()?.phone.trim() ?? '');
  protected readonly hours = computed(() => this.site()?.openingHours.trim() ?? '');
  protected readonly images = computed(() => this.site()?.showroomImages ?? []);
  protected readonly waze = computed(() => (this.address() ? wazeLink(this.address()) : null));
  protected readonly maps = computed(() => (this.address() ? mapsLink(this.address()) : null));
  protected readonly tel = computed(() => (this.phone() ? telLink(this.phone()) : null));
  /** Nothing filled yet: the page says the details are on their way. */
  protected readonly empty = computed(
    () => !this.address() && !this.phone() && !this.hours() && !this.images().length,
  );

  /** קובע את פרטי העמוד למנועי חיפוש: הכתובת והשעות בתיאור, תמונת האולם, והחנות כעסק מקומי. */
  constructor() {
    const seo = inject(SeoService);
    const origin = inject(SITE_ORIGIN);
    effect(() => {
      const details = [this.address(), this.hours()].filter(Boolean).join('. ');
      seo.set({
        title: 'אולם התצוגה',
        description: details ? `אולם התצוגה של פיניש: ${details}` : null,
        image: this.images()[0],
        canonical: SITE_LINKS.showroom,
        jsonLd: [storeJsonLd(this.site(), origin, LOGO)],
      });
    });
  }
}
