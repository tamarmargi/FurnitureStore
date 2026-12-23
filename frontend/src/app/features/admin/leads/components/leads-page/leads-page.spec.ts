import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { AdminLeadListItem, AdminLeadQuery } from '../../../../../models/admin-lead.model';
import { AdminLeadsApiService } from '../../../../../services/admin-leads-api.service';
import { SEARCH_DEBOUNCE_MS } from '../../../orders/components/orders-page/orders-page';
import { LeadsPage } from './leads-page';

/** פנייה ברשימה לבדיקה. */
function lead(id: number, overrides: Partial<AdminLeadListItem> = {}): AdminLeadListItem {
  return {
    id,
    type: 'Question',
    status: 'New',
    name: `לקוחה ${id}`,
    phone: '0501234567',
    email: 'dana@example.com',
    productId: null,
    productName: null,
    city: null,
    messageStart: null,
    isSpam: false,
    hasNote: false,
    createdAt: '2026-12-21T10:00:00Z',
    updatedAt: '2026-12-21T10:00:00Z',
    rowVersion: `r${id}`,
    ...overrides,
  };
}

describe('LeadsPage', () => {
  let fixture: ComponentFixture<LeadsPage>;
  let query: BehaviorSubject<ParamMap>;
  let queries: AdminLeadQuery[];
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    query = new BehaviorSubject(convertToParamMap({}));
    queries = [];
    TestBed.configureTestingModule({
      imports: [LeadsPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: query } },
        {
          provide: AdminLeadsApiService,
          useValue: {
            list: (q: AdminLeadQuery) => {
              queries.push(q);
              return of({
                items: [
                  lead(1, { type: 'Quote', productName: 'ספה פינתית', city: 'חיפה', hasNote: true }),
                  lead(2, { isSpam: true, messageStart: 'שלום, רציתי לשאול', phone: '' }),
                ],
                page: 1,
                pageSize: 25,
                total: 2,
                hasMore: false,
              });
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(LeadsPage);
    await fixture.whenStable();
  });

  it('opens on new leads and shows each lead with its type, subject and tags', () => {
    expect(queries).toEqual([{ status: 'new', type: null, spam: null, q: null, page: 1, pageSize: 25 }]);
    expect(el().querySelector('.tabs a.on')?.textContent?.trim()).toBe('חדשות');
    const rows = [...el().querySelectorAll('tbody tr')];
    expect(rows[0].textContent).toContain('הצעת מחיר');
    expect(rows[0].textContent).toContain('ספה פינתית');
    expect(rows[0].textContent).toContain('חיפה');
    expect(rows[0].querySelector('.phone')?.textContent).toBe('050-123-4567');
    expect(rows[0].textContent).toContain('יש הערה');
    expect(rows[1].querySelector('.tag.spam')?.textContent).toBe('חשוד כספאם');
    // No phone (D71): the email is shown instead.
    expect(rows[1].querySelector('.phone')?.textContent).toBe('dana@example.com');
  });

  it('does not reload when the same filters come back in the address', () => {
    query.next(convertToParamMap({ tab: 'new' }));
    expect(queries.length).toBe(1);
    query.next(convertToParamMap({ tab: 'closed' }));
    expect(queries.at(-1)?.status).toBe('closed');
  });

  it('keeps what she typed, trailing space included, when the search comes back from the address', async () => {
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'דנה ';
    search.dispatchEvent(new Event('input'));
    query.next(convertToParamMap({ q: 'דנה' }));
    await fixture.whenStable();
    expect(search.value).toBe('דנה ');

    // Back to an address without a search: the box empties.
    query.next(convertToParamMap({}));
    await fixture.whenStable();
    expect(search.value).toBe('');
  });

  it('from the dashboard, leaves out suspected spam and says so', async () => {
    query.next(convertToParamMap({ spam: 'false' }));
    await fixture.whenStable();
    expect(queries.at(-1)?.spam).toBe(false);
    expect(el().textContent).toContain('מוצגות רק פניות שלא נחשדו כספאם');
  });

  it('filters by type and searches after a pause', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const select = el().querySelector<HTMLSelectElement>('select')!;
    select.value = 'quote';
    select.dispatchEvent(new Event('change'));
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { type: 'quote' } }));

    vi.useFakeTimers();
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = '050';
    search.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    vi.useRealTimers();
    expect(navigate).toHaveBeenLastCalledWith([], expect.objectContaining({ queryParams: { q: '050' } }));
  });
});
