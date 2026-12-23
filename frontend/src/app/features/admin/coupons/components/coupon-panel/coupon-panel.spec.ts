import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCoupon, SaveCouponRequest } from '../../../../../models/admin-coupon.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { AdminCouponsApiService } from '../../../../../services/admin-coupons-api.service';
import { CouponsListState } from '../../coupons-list.state';
import { checkCoupon, CouponPanel, emptyCoupon, toSaveCoupon } from './coupon-panel';

/** קופון לבדיקה: 15% על ספות, עד 50 שימושים, שימש ב-3 הזמנות. */
function coupon(overrides: Partial<AdminCoupon> = {}): AdminCoupon {
  return {
    id: 5,
    code: 'SOFA-15',
    type: 'Percent',
    value: 15,
    minOrderAmount: 2000,
    categoryId: 2,
    categoryName: 'ספות',
    validFrom: '2026-12-01',
    validTo: null,
    usageLimit: 50,
    usedCount: 3,
    isActive: true,
    state: 'Active',
    orderCount: 3,
    updatedAt: '2026-12-01T10:00:00Z',
    rowVersion: 'c1',
    ...overrides,
  };
}

describe('coupon form helpers', () => {
  const valid = { ...emptyCoupon(), code: 'summer-10', value: '10' };

  it('checks the code, the value for its type, the minimum, the dates and the limit', () => {
    const message = (d: Partial<typeof valid>) => checkCoupon({ ...valid, ...d })?.message ?? null;
    expect(checkCoupon(valid)).toBeNull();
    expect(message({ code: 'ab' })).toContain('4 עד 30');
    expect(message({ code: 'קיץ-10' })).toContain('אותיות באנגלית');
    expect(checkCoupon({ ...valid, value: '' })).toEqual({ field: 'Value', message: 'חסר ערך ההנחה.' });
    expect(message({ value: '95' })).toBe('הנחה באחוזים חייבת להיות בין 1 ל-90.');
    expect(message({ type: 'FixedAmount', value: '95' })).toBeNull();
    expect(message({ value: '10.555' })).toContain('שתי ספרות');
    expect(checkCoupon({ ...valid, minOrderAmount: '0' })?.field).toBe('MinOrderAmount');
    expect(message({ minOrderAmount: '100.555' })).toContain('סכום המינימום');
    expect(checkCoupon({ ...valid, validFrom: '2026-12-10', validTo: '2026-12-01' })).toEqual({ field: 'ValidTo', message: 'תאריך הסיום מוקדם מתאריך ההתחלה.' });
    expect(checkCoupon({ ...valid, validFrom: '1999-01-01' })?.field).toBe('ValidFrom');
    expect(message({ usageLimit: '2.5' })).toContain('מספר שלם');
  });

  it('accepts one or two decimals (no floating-point false alarms)', () => {
    for (const value of ['19.9', '8.2', '33.3', '1.1', '4.35', '1.15']) {
      expect(checkCoupon({ ...valid, value })).toBeNull();
      expect(checkCoupon({ ...valid, type: 'FixedAmount', value, minOrderAmount: value })).toBeNull();
    }
  });

  it('sends the code in capitals and empty fields as null', () => {
    expect(toSaveCoupon(valid, null)).toEqual({
      code: 'SUMMER-10',
      type: 'Percent',
      value: 10,
      minOrderAmount: null,
      categoryId: null,
      validFrom: null,
      validTo: null,
      usageLimit: null,
      isActive: true,
      rowVersion: null,
    });
  });
});

describe('CouponPanel', () => {
  let fixture: ComponentFixture<CouponPanel>;
  let params: BehaviorSubject<ParamMap>;
  let query: BehaviorSubject<ParamMap>;
  /** Like the router: the snapshot holds the whole new address before either map emits. */
  let snapshot: { paramMap: ParamMap; queryParamMap: ParamMap };
  let sent: SaveCouponRequest[];
  let deletes: string[];
  let reloads: number;
  let navigations: { commands: unknown[]; extras: unknown }[];
  let update: (r: SaveCouponRequest) => Observable<AdminCoupon>;
  let confirmed: boolean;
  let get: () => Observable<AdminCoupon>;
  let gets: number;
  let tree: () => Observable<unknown>;
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;
  const original = HTMLDialogElement.prototype.showModal;

  /** פותח את החלון לכתובת הנתונה. */
  async function open(id: string, copy?: number): Promise<void> {
    snapshot = { paramMap: convertToParamMap({ id }), queryParamMap: convertToParamMap(copy ? { copy } : {}) };
    params.next(snapshot.paramMap);
    query.next(snapshot.queryParamMap);
    fixture = TestBed.createComponent(CouponPanel);
    await fixture.whenStable();
  }

  /** מקליד בשדה לפי התווית שלו. */
  async function type(label: string, value: string): Promise<void> {
    const field = [...el().querySelectorAll('label')].find((l) => l.textContent?.includes(label))!;
    const input = field.querySelector<HTMLInputElement>('input')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    params = new BehaviorSubject(convertToParamMap({ id: '5' }));
    query = new BehaviorSubject(convertToParamMap({}));
    snapshot = { paramMap: params.value, queryParamMap: query.value };
    sent = [];
    deletes = [];
    reloads = 0;
    navigations = [];
    confirmed = true;
    get = () => of(coupon());
    gets = 0;
    tree = () => of([{ id: 1, name: 'סלון', children: [{ id: 2, name: 'ספות', children: [] }] }]);
    update = (r) => of(coupon({ code: r.code, rowVersion: 'c2' }));
    vi.spyOn(window, 'confirm').mockImplementation(() => confirmed);
    TestBed.configureTestingModule({
      imports: [CouponPanel],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: params,
            queryParamMap: query,
            get snapshot() {
              return snapshot;
            },
          },
        },
        {
          provide: AdminCouponsApiService,
          useValue: {
            get: () => {
              gets++;
              return get();
            },
            update: (_id: number, r: SaveCouponRequest) => {
              sent.push(r);
              return update(r);
            },
            create: (r: SaveCouponRequest) => {
              sent.push(r);
              return of(coupon({ id: 9, code: r.code, orderCount: 0, usedCount: 0, rowVersion: 'n1' }));
            },
            delete: (_id: number, rowVersion: string) => {
              deletes.push(rowVersion);
              return of(undefined);
            },
          },
        },
        {
          provide: AdminCategoriesApiService,
          useValue: { tree: () => tree() },
        },
        { provide: CouponsListState, useValue: { reload: () => reloads++ } },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands, extras) => {
      navigations.push({ commands: commands as unknown[], extras });
      return Promise.resolve(true);
    });
  });

  afterEach(() => {
    HTMLDialogElement.prototype.showModal = original;
    vi.restoreAllMocks();
  });

  it('shows the coupon with its category picked, and offers only switching off once orders used it', async () => {
    await open('5');
    const options = [...el().querySelectorAll<HTMLOptionElement>('select option')];
    expect(options.map((o) => o.textContent?.trim())).toEqual(['כל החנות', 'סלון', '— ספות']);
    expect(options.find((o) => o.selected)?.textContent?.trim()).toBe('— ספות');
    expect(el().textContent).toContain('שימש ב-3 הזמנות');
    expect(button('מחיקת הקופון')).toBeUndefined();
  });

  it('saves an edit with its rowVersion and reloads the list', async () => {
    await open('5');
    expect(button('שמירה').disabled).toBe(true);
    await type('מספר שימושים', '100');
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([
      expect.objectContaining({ code: 'SOFA-15', value: 15, minOrderAmount: 2000, categoryId: 2, usageLimit: 100, rowVersion: 'c1' }),
    ]);
    expect(reloads).toBe(1);
  });

  it('creates a coupon with a random code and moves to its address', async () => {
    await open('new');
    button('קוד אקראי').click();
    await fixture.whenStable();
    await type('אחוז (1', '20');
    button('יצירה').click();
    await fixture.whenStable();

    expect(sent[0].code).toMatch(/^FINISH-[A-Z2-9]{4}$/);
    expect(sent[0]).toMatchObject({ type: 'Percent', value: 20, rowVersion: null });
    // The list's filters stay; only ?copy= goes.
    expect(navigations.at(-1)).toEqual({
      commands: ['..', 9],
      extras: expect.objectContaining({ queryParams: { copy: null }, queryParamsHandling: 'merge', replaceUrl: true }),
    });
  });

  it('closes back to the list with its filters, dropping ?copy=', async () => {
    await open('5');
    el().querySelector<HTMLButtonElement>('.close')!.click();
    expect(navigations.at(-1)).toEqual({
      commands: ['..'],
      extras: expect.objectContaining({ queryParams: { copy: null }, queryParamsHandling: 'merge' }),
    });
  });

  it('moves from a saved copy to the new coupon without reloading or emptying it', async () => {
    await open('new', 5);
    await type('קוד', 'SOFA-20');
    const before = gets;
    button('יצירה').click();
    await fixture.whenStable();
    // The router emits the query first, then the id: the half-way emission must not reset the form.
    snapshot = { paramMap: convertToParamMap({ id: '9' }), queryParamMap: convertToParamMap({}) };
    query.next(snapshot.queryParamMap);
    await fixture.whenStable();
    expect(el().querySelector<HTMLInputElement>('input.code')!.value).toBe('SOFA-20');
    params.next(snapshot.paramMap);
    await fixture.whenStable();

    expect(gets).toBe(before);
    expect(el().querySelector<HTMLInputElement>('input.code')!.value).toBe('SOFA-20');
    expect(el().textContent).toContain('שימושים: 0');
  });

  it('duplicates: the same terms, no code, and leaving asks first', async () => {
    await open('5');
    button('שכפול').click();
    expect(navigations.at(-1)).toEqual({
      commands: ['..', 'new'],
      extras: expect.objectContaining({ queryParams: { copy: 5 } }),
    });

    await open('new', 5);
    expect(el().textContent).toContain('עותק של SOFA-15');
    const value = (id: string) => el().querySelector<HTMLInputElement | HTMLSelectElement>(`#coupon-${id}`)!.value;
    expect(value('Code')).toBe('');
    expect(value('Value')).toBe('15');
    expect(value('MinOrderAmount')).toBe('2000');
    expect(value('CategoryId')).toBe('2');
    expect(value('ValidFrom')).toBe('2026-12-01');
    expect(value('UsageLimit')).toBe('50');
    expect(el().querySelector<HTMLInputElement>('input[type="checkbox"]')!.checked).toBe(true);
    confirmed = false;
    expect(await fixture.componentInstance.canLeave()).toBe(false);
  });

  it('keeps her changes on a conflict and loads the current coupon only when she asks', async () => {
    update = () => throwError(() => new ApiError(409, 'x', null, {}, null, { current: coupon({ value: 25, rowVersion: 'c9' }) }));
    await open('5');
    await type('אחוז (1', '30');
    button('שמירה').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    expect(el().querySelector<HTMLInputElement>('input[type="number"]')!.value).toBe('30');
    button('טעינת הגרסה העדכנית').click();
    await fixture.whenStable();
    expect(el().querySelector<HTMLInputElement>('input[type="number"]')!.value).toBe('25');
  });

  it('shows the field error the server returns, marks the field and moves the focus there', async () => {
    update = () => throwError(() => new ApiError(422, 'x', null, { Code: ['הקוד כבר קיים.'] }, null, null));
    await open('5');
    await type('קוד', 'OTHER-1');
    button('שמירה').click();
    await fixture.whenStable();
    expect(el().querySelector('.error')?.textContent).toBe('הקוד כבר קיים.');
    expect(el().querySelector('#coupon-Code')!.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement?.id).toBe('coupon-Code');
  });

  it('marks the field of a problem found before sending', async () => {
    await open('5');
    await type('אחוז (1', '95');
    button('שמירה').click();
    await fixture.whenStable();
    expect(sent).toEqual([]);
    expect(el().querySelector('#coupon-Value')!.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement?.id).toBe('coupon-Value');
  });

  it('keeps the saved category shown when the tree fails, and locks the choice', async () => {
    tree = () => throwError(() => new Error('down'));
    await open('5');
    const select = el().querySelector<HTMLSelectElement>('#coupon-CategoryId')!;
    expect([...select.options].find((o) => o.selected)?.textContent?.trim()).toBe('ספות');
    expect(select.disabled).toBe(true);
    expect(el().textContent).toContain('לא הצלחנו לטעון את הקטגוריות');
  });

  it('deletes an unused coupon only after she confirms', async () => {
    get = () => of(coupon({ orderCount: 0, usedCount: 0 }));
    await open('5');
    confirmed = false;
    button('מחיקת הקופון').click();
    expect(deletes).toEqual([]);
    confirmed = true;
    button('מחיקת הקופון').click();
    await fixture.whenStable();
    expect(deletes).toEqual(['c1']);
    expect(navigations.at(-1)?.commands).toEqual(['..']);
  });

  it('keeps her unsaved changes when a delete meets a newer version', async () => {
    get = () => of(coupon({ orderCount: 0, usedCount: 0 }));
    await open('5');
    TestBed.inject(AdminCouponsApiService).delete = () =>
      throwError(() => new ApiError(409, 'x', null, {}, null, { current: coupon({ value: 25, orderCount: 0, rowVersion: 'c9' }) }));
    await type('אחוז (1', '30');
    button('מחיקת הקופון').click();
    await fixture.whenStable();

    expect(el().querySelector('.conflict')).not.toBeNull();
    expect(el().querySelector<HTMLInputElement>('#coupon-Value')!.value).toBe('30');
  });

  it('offers only switching off once the server says orders used it', async () => {
    get = () => of(coupon({ orderCount: 0, usedCount: 0 }));
    await open('5');
    get = () => of(coupon({ orderCount: 2, usedCount: 2 }));
    TestBed.inject(AdminCouponsApiService).delete = () =>
      throwError(() => new ApiError(422, 'הקופון כבר שימש בהזמנות.', null, {}, null, null));
    button('מחיקת הקופון').click();
    await fixture.whenStable();

    expect(el().querySelector('.error')?.textContent).toBe('הקופון כבר שימש בהזמנות.');
    expect(button('מחיקת הקופון')).toBeUndefined();
    expect(el().textContent).toContain('שימש ב-2 הזמנות');
  });
});
