import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { LayoutState } from '../../../../core/layout/layout.state';
import { categoryLink, SITE_LINKS, wazeLink } from '../../../../core/layout/site-links';
import { LOGO, SeoService } from '../../../../core/seo/seo.service';
import { SITE_ORIGIN } from '../../../../core/seo/site-origin';
import { storeJsonLd } from '../../../../core/seo/structured-data';
import { transferCached } from '../../../../core/transfer-cached';
import { ContentApiService } from '../../../../services/content-api.service';
import { ProductsApiService } from '../../../../services/products-api.service';
import { srcsetOf } from '../../../../shared/image';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { ProductCard } from '../../../catalog/components/product-card/product-card';
import { HeroCarousel } from '../hero-carousel/hero-carousel';

/**
 * The home page (T-26, F01, F05, F23, D54): the owner's banners, "קנו לפי חדר" tiles for every main category in the
 * menu with "החל מ-X ₪", "מבצעי השבוע" (the products she marked first, then products on sale) and the showroom.
 * Rendered on the server; a part that could not load is left out instead of failing the page. Search engines get the
 * store as a local business (address and phone, D57).
 */
@Component({
  selector: 'app-home-page',
  imports: [RouterLink, ShekelPipe, ProductCard, HeroCarousel],
  templateUrl: './home-page.html',
  styleUrl: './home-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HomePage {
  private readonly layout = inject(LayoutState);

  protected readonly links = SITE_LINKS;
  protected readonly categoryLink = categoryLink;
  protected readonly srcsetOf = srcsetOf;

  protected readonly banners = toSignal(
    transferCached('home-banners', inject(ContentApiService).getBanners()).pipe(
      catchError(() => of([])),
    ),
    { initialValue: [] },
  );
  protected readonly deals = toSignal(
    transferCached('home-deals', inject(ProductsApiService).getWeeklyDeals()).pipe(
      catchError(() => of([])),
    ),
    { initialValue: [] },
  );
  /** The main categories in the menu, in the menu's order (D54). */
  protected readonly rooms = this.layout.menu;
  protected readonly site = this.layout.site;
  protected readonly waze = computed(() => {
    const address = this.site()?.address;
    return address ? wazeLink(address) : null;
  });

  /** קובע את פרטי דף הבית למנועי חיפוש, עם פרטי החנות כעסק מקומי ברגע שהם נטענים. */
  constructor() {
    const seo = inject(SeoService);
    const origin = inject(SITE_ORIGIN);
    effect(() =>
      seo.set({
        title: 'פיניש · ריהוט ומזרנים',
        canonical: SITE_LINKS.home,
        jsonLd: [storeJsonLd(this.site(), origin, LOGO)],
      }),
    );
  }
}
