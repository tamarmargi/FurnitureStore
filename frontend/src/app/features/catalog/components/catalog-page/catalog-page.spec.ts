import { Component, PLATFORM_ID, RESPONSE_INIT, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { convertToParamMap, DefaultUrlSerializer, provideRouter, Router, UrlTree } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { LayoutState, TreeState } from '../../../../core/layout/layout.state';
import { SeoPage, SeoService } from '../../../../core/seo/seo.service';
import { SITE_ORIGIN } from '../../../../core/seo/site-origin';
import { TransferCache } from '../../../../core/transfer-cached';
import { CategoryNode } from '../../../../models/category.model';
import { CategoriesApiService } from '../../../../services/categories-api.service';
import { CatalogListState, CatalogStatus, FilterChip } from '../../catalog-list.state';
import { CatalogContext, parseQuery } from '../../catalog-query';
import { categoryMatcher } from '../../catalog.routes';
import { CatalogPage } from './catalog-page';

@Component({ template: '' })
class Blank {}

const BEDROOM: CategoryNode = {
  id: 1,
  name: 'חדר שינה',
  slug: 'bedroom',
  path: 'bedroom',
  imageUrl: null,
  showInMenu: true,
  fromPrice: 2090,
  children: [],
  bannerUrl: null,
  topText: null,
  seoTitle: null,
  seoDescription: null,
};

/**
 * The page's own logic (SEO details, old-address lookup, 301 / 404 / 503) with a fake list and an empty template:
 * the list, filters and grid have tests of their own.
 */
describe('CatalogPage', () => {
  let seoPages: SeoPage[];
  let noindexTitles: string[];
  let response: { status?: number };
  let redirect: () => Observable<string | null>;
  let navigations: string[];

  /** פותח את העמוד בכתובת הנתונה, עם רשימה מדומה במצב הנתון. */
  async function open(url: string, status: CatalogStatus = 'ready', chips: string[] = []): Promise<CatalogPage> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ matcher: categoryMatcher, component: Blank }]),
        { provide: PLATFORM_ID, useValue: 'server' },
        { provide: RESPONSE_INIT, useValue: response },
        { provide: SITE_ORIGIN, useValue: 'https://shop.test' },
        { provide: TransferCache, useValue: { wrap: <T>(_key: string, source: Observable<T>) => source } },
        {
          provide: LayoutState,
          useValue: { tree: signal<TreeState>([BEDROOM]), menu: signal([BEDROOM]) },
        },
        { provide: CategoriesApiService, useValue: { getRedirect: () => redirect() } },
        {
          provide: SeoService,
          useValue: {
            set: (page: SeoPage) => seoPages.push(page),
            noindex: (title: string) => noindexTitles.push(title),
          },
        },
      ],
    });
    const tree = new DefaultUrlSerializer().parse(url);
    const path = tree.root.children['primary'].segments.slice(1).map((s) => s.path.toLowerCase()).join('/');
    const context: CatalogContext = { category: path, saleMode: false };
    const list = {
      context: signal(context),
      query: signal(parseQuery(convertToParamMap(tree.queryParams), context)),
      status: signal<CatalogStatus>(status),
      chips: signal<FilterChip[]>(chips.map((label) => ({ id: label, label, remove: () => {} }))),
    };
    TestBed.overrideComponent(CatalogPage, {
      set: { template: '', providers: [{ provide: CatalogListState, useValue: list }] },
    });
    const router = TestBed.inject(Router);
    await router.navigateByUrl(url);
    vi.spyOn(router, 'navigateByUrl').mockImplementation((target: string | UrlTree) => {
      navigations.push(router.serializeUrl(target as UrlTree));
      return Promise.resolve(true);
    });
    const fixture = TestBed.createComponent(CatalogPage);
    await fixture.whenStable();
    return fixture.componentInstance;
  }

  /** קורא מצב מוגן של העמוד. */
  const state = (page: CatalogPage) =>
    page as unknown as { notFound(): boolean; lookupFailed(): boolean; checkingRedirect(): boolean };

  beforeEach(() => {
    seoPages = [];
    noindexTitles = [];
    response = {};
    navigations = [];
    redirect = () => of(null);
  });

  it('gives a filtered page its filters in the title and in the canonical address, without the sort', async () => {
    await open('/category/bedroom?attr=color:1&sort=newest&page=2', 'ready', ['אפור']);

    expect(seoPages.at(-1)).toEqual(
      expect.objectContaining({
        title: 'חדר שינה · אפור',
        canonical: '/category/bedroom?attr=color:1',
        description: 'חדר שינה בפיניש, החל מ-2,090 ₪. הובלה והרכבה עד הבית ועד 12 תשלומים.',
      }),
    );
    expect(navigations).toEqual([]);
  });

  it('moves an old category address to its new one with the same filters (301)', async () => {
    redirect = () => of('bedroom');

    await open('/category/old-beds?inStock=true', 'notFound');

    expect(response.status).toBe(301);
    expect(navigations).toEqual(['/category/bedroom?inStock=true']);
  });

  it('shows "not found" only after the lookup found no new address', async () => {
    let answer: (value: string | null) => void = () => {};
    redirect = () => new Observable<string | null>((s) => void (answer = (v) => (s.next(v), s.complete())));
    const page = await open('/category/nothing', 'notFound');
    expect(state(page).checkingRedirect()).toBe(true);
    expect(state(page).notFound()).toBe(false);

    answer(null);

    expect(state(page).notFound()).toBe(true);
    expect(navigations).toEqual([]);
  });

  it('answers 503 and noindex when the lookup itself fails', async () => {
    redirect = () => throwError(() => new Error('down'));

    const page = await open('/category/old-beds', 'notFound');

    expect(state(page).lookupFailed()).toBe(true);
    expect(state(page).notFound()).toBe(false);
    expect(response.status).toBe(503);
    expect(noindexTitles).toEqual(['שגיאה בטעינת העמוד']);
  });

  it('moves an address written in capitals to the lowercase one (301)', async () => {
    await open('/category/Bedroom?inStock=true');

    expect(response.status).toBe(301);
    expect(navigations).toEqual(['/category/bedroom?inStock=true']);
  });
});
