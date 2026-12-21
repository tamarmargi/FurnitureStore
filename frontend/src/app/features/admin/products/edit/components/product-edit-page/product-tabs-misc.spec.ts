import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { AdminProductsApiService } from '../../../../../../services/admin-products-api.service';
import { productRow } from '../../../admin-product.fixtures';
import { adminProduct } from '../../product-edit.fixtures';
import { ProductEditState, toRequest } from '../../product-edit.state';
import { RelatedTab } from '../related-tab/related-tab';
import { SeoTab } from '../seo-tab/seo-tab';
import { HistoryTab } from '../history-tab/history-tab';

describe('RelatedTab', () => {
  let fixture: ComponentFixture<RelatedTab>;
  let state: ProductEditState;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      imports: [RelatedTab],
      providers: [
        ProductEditState,
        {
          provide: AdminProductsApiService,
          useValue: { list: () => of({ items: [productRow(5), productRow(7, { name: 'כורסה' })], page: 1, pageSize: 25, total: 2, hasMore: false }) },
        },
        { provide: AdminProductEditApiService, useValue: { get: () => of(adminProduct({ id: 3, name: 'שולחן' })) } },
      ],
    });
    state = TestBed.inject(ProductEditState);
    state.saved.set(adminProduct());
    state.draft.set(toRequest(adminProduct({ related: [{ productId: 3, type: 'Complete' }] })));
    fixture = TestBed.createComponent(RelatedTab);
    fixture.detectChanges();
  });

  afterEach(() => vi.useRealTimers());

  it('names the linked products, finds others (not the product itself) and adds them with the chosen type', () => {
    expect(el().querySelector('tbody th')?.textContent).toBe('שולחן');

    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'כור';
    search.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(400);
    fixture.detectChanges();

    const results = [...el().querySelectorAll('.results li')];
    expect(results.length).toBe(1);
    results[0].querySelector('button')!.click();
    expect(state.draft().related).toEqual([
      { productId: 3, type: 'Complete' },
      { productId: 7, type: 'Similar' },
    ]);
  });
});

describe('SeoTab', () => {
  let fixture: ComponentFixture<SeoTab>;
  let state: ProductEditState;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [SeoTab],
      providers: [ProductEditState, { provide: AdminProductEditApiService, useValue: { suggestSlug: () => of('sofa-prague-2') } }],
    });
    state = TestBed.inject(ProductEditState);
    state.saved.set(adminProduct());
    state.draft.set(toRequest(adminProduct({ shortLine: 'ספה תלת מושבית' })));
    fixture = TestBed.createComponent(SeoTab);
    await fixture.whenStable();
  });

  it('previews the result from the name and short line, and says a new address keeps the old one as 301', async () => {
    expect(el().querySelector('.preview .title')?.textContent).toBe('ספה פראג · פיניש');
    expect(el().querySelector('.preview .desc')?.textContent).toBe('ספה תלת מושבית');

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('הצעה מהשם'))!.click();
    await fixture.whenStable();

    expect(state.draft().slug).toBe('sofa-prague-2');
    expect(el().textContent).toContain('הכתובת הישנה תפנה לחדשה (301)');
  });

  it('writes the address in lowercase with hyphens', () => {
    const slug = el().querySelector<HTMLInputElement>('.slug input')!;
    slug.value = ' Sofa Rome ';
    slug.dispatchEvent(new Event('change'));

    expect(state.draft().slug).toBe('sofa-rome');
  });
});

describe('HistoryTab', () => {
  it('lists the changes and asks to restore a version that can be restored', async () => {
    TestBed.configureTestingModule({
      imports: [HistoryTab],
      providers: [
        {
          provide: AdminProductEditApiService,
          useValue: {
            history: () =>
              of([
                {
                  id: 4,
                  action: 'Updated',
                  changedBy: 'admin@b.co',
                  changedAt: '2026-12-20T10:00:00Z',
                  changes: [{ field: 'Name', before: 'ישן', after: 'חדש' }],
                  canRestore: true,
                },
              ]),
          },
        },
      ],
    });
    const fixture = TestBed.createComponent(HistoryTab);
    fixture.componentRef.setInput('productId', 5);
    const asked: number[] = [];
    fixture.componentInstance.restoreRequested.subscribe((e) => asked.push(e.id));
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.textContent).toContain('עודכן');
    expect(el.querySelector('.changes li')?.textContent).toContain('ישן');
    el.querySelector<HTMLButtonElement>('button')!.click();
    expect(asked).toEqual([4]);
  });
});
