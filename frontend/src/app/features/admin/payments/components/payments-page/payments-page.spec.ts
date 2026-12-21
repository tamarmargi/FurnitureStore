import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminPayment, Paged } from '../../../../../models/admin-order.model';
import { AdminPaymentsApiService } from '../../../../../services/admin-payments-api.service';
import { parsePaymentsAddress } from '../../payments-list.state';
import { PaymentsPage } from './payments-page';

/** עסקה לבדיקה, עם התראה פתוחה. */
function payment(id: number, overrides: Partial<AdminPayment> = {}): AdminPayment {
  return {
    id,
    orderId: 7,
    orderNumber: 177007,
    transactionId: `T${id}`,
    amount: 4500,
    installments: 1,
    approvalNumber: '1234',
    status: 'Approved',
    source: 'Callback',
    attentionReason: 'PaidAfterCancel',
    needsAttention: true,
    receivedAt: '2026-12-20T09:00:00Z',
    resolvedAt: null,
    resolvedBy: null,
    resolutionNote: null,
    rowVersion: `rv${id}`,
    ...overrides,
  };
}

describe('parsePaymentsAddress', () => {
  it('reads the tab and page, with the open alerts and page 1 by default', () => {
    expect(parsePaymentsAddress(convertToParamMap({ state: 'resolved', page: '2' }))).toEqual({ state: 'resolved', page: 2 });
    expect(parsePaymentsAddress(convertToParamMap({ state: 'x', page: 'y' }))).toEqual({ state: 'open', page: 1 });
  });
});

describe('PaymentsPage', () => {
  let fixture: ComponentFixture<PaymentsPage>;
  let address: BehaviorSubject<ParamMap>;
  let lists: { state: string; page: number }[];
  let resolve: () => Observable<AdminPayment>;
  let resolved: { id: number; rowVersion: string; note: string | null }[];
  let toasts: string[];
  const el = () => fixture.nativeElement as HTMLElement;

  /** לוחץ על כפתור לפי הטקסט שלו. */
  async function press(text: string): Promise<void> {
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes(text))!.click();
    await fixture.whenStable();
  }

  beforeEach(async () => {
    address = new BehaviorSubject(convertToParamMap({}));
    lists = [];
    resolved = [];
    toasts = [];
    resolve = () => of(payment(1, { needsAttention: false, resolvedAt: '2026-12-21T10:00:00Z', resolvedBy: 'admin@b.co' }));
    TestBed.configureTestingModule({
      imports: [PaymentsPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: address } },
        {
          provide: AdminPaymentsApiService,
          useValue: {
            list: (state: string, page: number): Observable<Paged<AdminPayment>> => {
              lists.push({ state, page });
              return of({ items: [payment(1), payment(2, { orderId: null, orderNumber: null, attentionReason: 'NoMatchingOrder' })], page, pageSize: 25, total: 2, hasMore: false });
            },
            resolve: (id: number, rowVersion: string, note: string | null) => {
              resolved.push({ id, rowVersion, note });
              return resolve();
            },
          },
        },
        { provide: ToastService, useValue: { show: (t: string) => toasts.push(t) } },
      ],
    });
    fixture = TestBed.createComponent(PaymentsPage);
    await fixture.whenStable();
  });

  it('lists the open alerts with their reason and order', () => {
    expect(lists).toEqual([{ state: 'open', page: 1 }]);
    expect([...el().querySelectorAll('.reason')].map((r) => r.textContent?.trim())).toEqual([
      'שולמה אחרי שההזמנה בוטלה',
      'אין הזמנה מתאימה',
    ]);
    expect(el().querySelector('a.order')?.textContent).toBe('הזמנה 177007');
  });

  it('closes an alert with the note written and the row version shown', async () => {
    await press('טופלה');
    const note = el().querySelector<HTMLTextAreaElement>('textarea')!;
    note.value = ' הוחזר בנדרים פלוס ';
    note.dispatchEvent(new Event('input'));

    await press('סימון כמטופלת');

    expect(resolved).toEqual([{ id: 1, rowVersion: 'rv1', note: 'הוחזר בנדרים פלוס' }]);
    expect(toasts).toEqual(['ההתראה סומנה כמטופלת.']);
    expect(el().querySelector('.resolved')?.textContent).toContain('admin@b.co');
  });

  it('shows the current row when the transaction changed meanwhile (409)', async () => {
    const current = payment(1, { needsAttention: false, resolvedAt: '2026-12-21T10:00:00Z', resolvedBy: 'other@b.co' });
    resolve = () => throwError(() => new ApiError(409, 'עודכנה', null, {}, null, { current }));

    await press('טופלה');
    await press('סימון כמטופלת');

    expect(toasts).toEqual(['העסקה עודכנה בינתיים. מוצגים הנתונים העדכניים.']);
    expect(el().querySelector('.resolved')?.textContent).toContain('other@b.co');
  });

  it('loads another page from the address', async () => {
    address.next(convertToParamMap({ state: 'all', page: '2' }));
    await fixture.whenStable();

    expect(lists.at(-1)).toEqual({ state: 'all', page: 2 });
  });

  it('keeps the form open with the message when closing failed', async () => {
    resolve = () => throwError(() => new ApiError(422, 'ההתראה כבר נסגרה.', null, {}, null, null));

    await press('טופלה');
    await press('סימון כמטופלת');

    expect(el().querySelector('.error')?.textContent).toBe('ההתראה כבר נסגרה.');
  });
});
