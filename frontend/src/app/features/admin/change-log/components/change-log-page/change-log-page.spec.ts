import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { ChangeLogEntry, ChangeLogQuery } from '../../../../../models/admin-change-log.model';
import { AdminChangeLogApiService } from '../../../../../services/admin-change-log-api.service';
import { actionLabel, entryLink, fieldLabel, typeLabel } from '../../change-log-labels';
import { parseChangeLogAddress, toChangeLogAddress } from '../../change-log-list.state';
import { ChangeLogPage } from './change-log-page';

/** רשומה ביומן לבדיקה. */
function entry(id: number, overrides: Partial<ChangeLogEntry> = {}): ChangeLogEntry {
  return {
    id,
    entityType: 'Coupon',
    entityId: 5,
    entityName: 'SUMMER-10',
    action: 'Updated',
    changedBy: 'admin@store.test',
    changedAt: '2026-12-22T10:00:00Z',
    itemDeleted: false,
    changes: [{ field: 'ערך', before: '10', after: '15' }],
    ...overrides,
  };
}

describe('change log labels', () => {
  it('names kinds, actions and fields (product keys as in its history tab)', () => {
    expect(typeLabel('Coupon')).toBe('קופון');
    expect(typeLabel('Other')).toBe('Other');
    expect(actionLabel('Bulk.Hide')).toBe('הסתרה');
    expect(actionLabel('Invited')).toBe('נוסף/ה ונשלחה הזמנה');
    // The server writes product keys with a small first letter.
    expect(fieldLabel({ entityType: 'Product' }, 'sku')).toBe('מק״ט');
    expect(fieldLabel({ entityType: 'Product' }, 'variants')).toBe('וריאציות');
    expect(fieldLabel({ entityType: 'Product' }, 'percent')).toBe('אחוז');
    expect(actionLabel('Bulk.Delete')).toBe('מחיקה');
    expect(fieldLabel({ entityType: 'Coupon' }, 'ערך')).toBe('ערך');
  });

  it('links each kind to where it is edited, and nothing for what was deleted', () => {
    const link = (entityType: string, entityId: number, action: string, itemDeleted = false) =>
      entryLink({ entityType, entityId, action, itemDeleted });
    expect(link('Product', 3, 'Updated')).toBe('/admin/products/3');
    expect(link('Category', 0, 'Reordered')).toBe('/admin/categories');
    expect(link('CategoryAttributes', 4, 'Updated')).toBe('/admin/categories/4');
    expect(link('Banner', 2, 'Created')).toBe('/admin/content/banners/2');
    expect(link('StoreDetails', 0, 'Updated')).toBe('/admin/content/store');
    expect(link('Coupon', 5, 'Deleted')).toBeNull();
    expect(link('Product', 3, 'Bulk.Delete')).toBeNull();
    expect(link('AdminUser', 5, 'Removed')).toBeNull();
    // An older entry of an item deleted since.
    expect(link('Coupon', 5, 'Updated', true)).toBeNull();
  });

  it('reads and writes the address, ignoring bad values', () => {
    expect(parseChangeLogAddress(convertToParamMap({ type: 'Nope', from: '22-12-2026', page: '0' }))).toEqual({
      type: null,
      q: null,
      from: null,
      to: null,
      page: 1,
    });
    const f = { type: 'Coupon', q: 'קיץ', from: '2026-12-01', to: '2026-12-31', page: 2 };
    expect(parseChangeLogAddress(convertToParamMap(toChangeLogAddress(f)))).toEqual(f);
    expect(toChangeLogAddress({ type: null, q: null, from: null, to: null, page: 1 })).toEqual({});
  });
});

describe('ChangeLogPage', () => {
  let fixture: ComponentFixture<ChangeLogPage>;
  let query: BehaviorSubject<ParamMap>;
  let queries: ChangeLogQuery[];
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    query = new BehaviorSubject(convertToParamMap({ type: 'Coupon' }));
    queries = [];
    TestBed.configureTestingModule({
      imports: [ChangeLogPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: query } },
        {
          provide: AdminChangeLogApiService,
          useValue: {
            list: (q: ChangeLogQuery) => {
              queries.push(q);
              return of({
                items: [
                  entry(1),
                  entry(2, { action: 'Deleted', changes: [{ field: 'קוד', before: 'OLD-1', after: null }] }),
                  entry(3, { entityType: 'Product', entityId: 9, entityName: null, changes: [{ field: 'sku', before: null, after: 'S-1' }] }),
                  entry(4, { itemDeleted: true }),
                ],
                page: 1,
                pageSize: 50,
                total: 4,
                hasMore: false,
              });
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ChangeLogPage);
    await fixture.whenStable();
  });

  it('loads the filters in the address and shows each entry with its changes', () => {
    expect(queries).toEqual([{ type: 'Coupon', q: null, from: null, to: null, page: 1, pageSize: 50 }]);
    const items = [...el().querySelectorAll('.log > li')];
    expect(items[0].querySelector('a')?.getAttribute('href')).toBe('/admin/coupons/5');
    expect(items[0].textContent).toContain('עודכן');
    expect(items[0].querySelector('.changes s')?.textContent).toBe('10');
    expect(items[0].querySelector('.changes')?.textContent).toContain('15');
    // Deleted: the name without a link.
    expect(items[1].querySelector('a')).toBeNull();
    expect(items[1].querySelector('strong')?.textContent).toBe('SUMMER-10');
    // An old product entry without a name, and its field in Hebrew.
    expect(items[2].querySelector('a')?.textContent).toBe('#9');
    expect(items[2].querySelector('.field')?.textContent).toBe('מק״ט');
    // Updated before it was deleted: no link either.
    expect(items[3].querySelector('a')).toBeNull();
    expect(items[0].querySelector('.changes')?.textContent).toContain('היה:');
    expect(el().querySelector<HTMLSelectElement>('select')!.value).toBe('Coupon');
  });

  it('filters by kind and dates through the address', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const select = el().querySelector<HTMLSelectElement>('select')!;
    select.value = '';
    select.dispatchEvent(new Event('change'));
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: {} }));

    const from = el().querySelector<HTMLInputElement>('input[type="date"]')!;
    from.value = '2026-12-01';
    from.dispatchEvent(new Event('change'));
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { type: 'Coupon', from: '2026-12-01' } }));
  });
});
