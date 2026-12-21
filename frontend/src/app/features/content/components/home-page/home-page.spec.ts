import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { LayoutState } from '../../../../core/layout/layout.state';
import { CategoryNode } from '../../../../models/category.model';
import { ProductCard } from '../../../../models/product.model';
import { SiteInfo } from '../../../../models/site.model';
import { ContentApiService } from '../../../../services/content-api.service';
import { ProductsApiService } from '../../../../services/products-api.service';
import { HomePage } from './home-page';

/** חדר (קטגוריה ראשית) לבדיקה. */
function room(id: number, fromPrice: number | null): CategoryNode {
  return {
    id,
    name: `חדר ${id}`,
    slug: `room-${id}`,
    path: `room-${id}`,
    imageUrl: null,
    showInMenu: true,
    fromPrice,
    children: [],
    bannerUrl: null,
    topText: null,
    seoTitle: null,
    seoDescription: null,
  };
}

const DEAL: ProductCard = {
  id: 7,
  name: 'ספה דגם ונציה',
  slug: 'venice',
  imageUrl: null,
  isPriceOnRequest: false,
  minPrice: 3990,
  maxPrice: 3990,
  price: 3490,
  compareAtPrice: 3990,
  savings: 500,
  isOnSale: true,
  isInStock: true,
  labels: [],
  swatches: [],
} as unknown as ProductCard;

describe('HomePage', () => {
  let fixture: ComponentFixture<HomePage>;
  let deals: () => Observable<ProductCard[]>;
  const site = signal<SiteInfo | null>(null);
  const menu = signal<CategoryNode[]>([]);
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את דף הבית. */
  async function open(): Promise<void> {
    TestBed.configureTestingModule({
      imports: [HomePage],
      providers: [
        provideRouter([]),
        { provide: LayoutState, useValue: { site, menu } },
        { provide: ContentApiService, useValue: { getBanners: () => of([]) } },
        { provide: ProductsApiService, useValue: { getWeeklyDeals: () => deals() } },
      ],
    });
    fixture = TestBed.createComponent(HomePage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    deals = () => of([DEAL]);
    site.set(null);
    menu.set([room(1, 2900), room(2, null)]);
  });

  it('shows a tile for every main category in the menu, with "החל מ" when there is a price', async () => {
    await open();

    const tiles = el().querySelectorAll('.room');
    expect(tiles.length).toBe(2);
    expect(tiles[0].getAttribute('href')).toBe('/category/room-1');
    expect(tiles[0].textContent).toContain('החל מ-');
    expect(tiles[1].querySelector('.from')).toBeNull();
  });

  it('shows the weekly deals with a link to all sales', async () => {
    await open();

    expect(el().querySelectorAll('.deals app-product-card').length).toBe(1);
    expect(el().querySelector<HTMLAnchorElement>('.deals .all')?.getAttribute('href')).toBe('/sale');
  });

  it('leaves out the deals when they could not load, and the page still works', async () => {
    deals = () => throwError(() => new Error('down'));

    await open();

    expect(el().querySelector('.deals')).toBeNull();
    expect(el().querySelector('app-hero-carousel')).not.toBeNull();
  });

  it('shows the showroom address, hours and a Waze link when the owner filled them', async () => {
    site.set({
      storeName: 'פיניש',
      address: 'הגפן 12, בית שמש',
      phone: '02-0000000',
      openingHours: 'כל יום 07:00–01:00',
      showroomImages: [],
      topBar: [],
    });

    await open();

    const showroom = el().querySelector('.showroom')!;
    expect(showroom.textContent).toContain('הגפן 12, בית שמש');
    expect(showroom.textContent).toContain('כל יום 07:00–01:00');
    expect(showroom.querySelector<HTMLAnchorElement>('a[href^="https://waze.com"]')).not.toBeNull();
  });
});
