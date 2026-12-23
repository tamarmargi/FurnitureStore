import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import {
  AdminOrderDetails,
  UpdateOrderDetailsRequest,
  UpdateOrderStatusRequest,
} from '../../../../../models/admin-order.model';
import { AdminOrdersApiService } from '../../../../../services/admin-orders-api.service';
import { orderDetails } from '../../admin-order.fixtures';
import { OrdersListState } from '../../orders-list.state';
import { OrderPanel } from './order-panel';

describe('OrderPanel', () => {
  let fixture: ComponentFixture<OrderPanel>;
  let get: () => Observable<AdminOrderDetails>;
  let updateStatus: (r: UpdateOrderStatusRequest) => Observable<AdminOrderDetails>;
  let updateDetails: (r: UpdateOrderDetailsRequest) => Observable<AdminOrderDetails>;
  let statusRequests: UpdateOrderStatusRequest[];
  let detailRequests: UpdateOrderDetailsRequest[];
  let reloads: number;
  let toasts: string[];
  let navigations: { commands: unknown; extras: unknown }[];
  const params = new BehaviorSubject(convertToParamMap({ id: '7' }));
  const el = () => fixture.nativeElement as HTMLElement;
  const buttons = () => [...el().querySelectorAll<HTMLButtonElement>('.next button')];
  const original = HTMLDialogElement.prototype.showModal;

  beforeEach(async () => {
    // jsdom has no showModal: a minimal stand-in that opens the dialog.
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    params.next(convertToParamMap({ id: '7' }));
    statusRequests = [];
    detailRequests = [];
    reloads = 0;
    toasts = [];
    navigations = [];
    get = () => of(orderDetails());
    updateStatus = (r) => of(orderDetails({ status: r.newStatus, rowVersion: 'rv2', allowedNextStatuses: [] }));
    updateDetails = (r) => of(orderDetails({ internalNotes: r.internalNotes ?? null, rowVersion: 'rv2' }));
    TestBed.configureTestingModule({
      imports: [OrderPanel],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params } },
        {
          provide: AdminOrdersApiService,
          useValue: {
            get: () => get(),
            history: () => of([]),
            deliveryWindows: () => of(['08:00–12:00']),
            updateStatus: (_id: number, r: UpdateOrderStatusRequest) => {
              statusRequests.push(r);
              return updateStatus(r);
            },
            updateDetails: (_id: number, r: UpdateOrderDetailsRequest) => {
              detailRequests.push(r);
              return updateDetails(r);
            },
          },
        },
        { provide: OrdersListState, useValue: { reload: () => reloads++ } },
        { provide: ToastService, useValue: { show: (t: string) => toasts.push(t) } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands, extras) => {
      navigations.push({ commands, extras });
      return Promise.resolve(true);
    });
    fixture = TestBed.createComponent(OrderPanel);
    await fixture.whenStable();
  });

  afterEach(() => (HTMLDialogElement.prototype.showModal = original));

  it('opens as a dialog with the order and the next steps the server allows', () => {
    expect(el().querySelector('dialog')?.open).toBe(true);
    expect(el().querySelector('h2')?.textContent?.trim()).toBe('הזמנה 177007');
    expect(buttons().map((b) => b.textContent?.trim())).toEqual(['העברה לייצור', 'מוכנה להובלה', 'ביטול ההזמנה']);
    expect(el().textContent).toContain('רבי עקיבא 10, בני ברק');
  });

  it('moves the order to the next status with the row version it showed, then refreshes the list', async () => {
    buttons()[0].click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(statusRequests).toEqual([
      expect.objectContaining({ newStatus: 'InProduction', rowVersion: 'rv1', note: null }),
    ]);
    expect(el().querySelector('.badge')?.textContent).toBe('בייצור');
    expect(reloads).toBe(1);
    expect(toasts).toEqual(['ההזמנה עברה ל"בייצור".']);
  });

  it('shows the current order with a message when someone else changed it first (409)', async () => {
    const current = orderDetails({ status: 'ReadyForDelivery', rowVersion: 'rv9', allowedNextStatuses: ['Delivered'] });
    updateStatus = () => throwError(() => new ApiError(409, 'עודכנה', null, {}, null, { current }));

    buttons()[0].click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(el().querySelector('.message')?.textContent).toContain('ההזמנה עודכנה בינתיים');
    expect(el().querySelector('.badge')?.textContent).toBe('מוכנה להובלה');
    expect(buttons().map((b) => b.textContent?.trim())).toEqual(['נמסרה ללקוח']);
    expect(reloads).toBe(1);
  });

  it('shows a refused change next to its field, and keeps the form open', async () => {
    updateStatus = () =>
      throwError(
        () =>
          new ApiError(400, 'שגיאה', null, { DeliveryWindow: ['יש לבחור חלון שעות מהרשימה.'] }, null, null),
      );
    get = () => of(orderDetails({ allowedNextStatuses: ['DeliveryScheduled'] }));
    params.next(convertToParamMap({ id: '8' }));
    await fixture.whenStable();
    buttons()[0].click();
    await fixture.whenStable();
    const form = el().querySelector('app-order-action-form')!;
    const date = form.querySelector<HTMLInputElement>('input[type="date"]')!;
    date.value = '2099-01-01';
    date.dispatchEvent(new Event('input'));
    const window = form.querySelector<HTMLSelectElement>('select')!;
    window.value = '08:00–12:00';
    window.dispatchEvent(new Event('change'));
    form.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(el().querySelector('.message')?.textContent).toBe('יש לתקן את השדות המסומנים.');
    expect(form.textContent).toContain('יש לבחור חלון שעות מהרשימה.');
  });

  it('saves the internal notes', async () => {
    const notes = el().querySelector<HTMLTextAreaElement>('#internal-notes')!;
    notes.value = '  להתקשר לפני ההובלה ';
    notes.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('שמירת ההערות'))!.click();
    await fixture.whenStable();

    expect(detailRequests).toEqual([{ rowVersion: 'rv1', internalNotes: 'להתקשר לפני ההובלה' }]);
    expect(toasts).toEqual(['ההערות נשמרו.']);
  });

  it('closes back to the list with the same filters, also on Escape', async () => {
    el().querySelector('dialog')!.dispatchEvent(new Event('cancel', { cancelable: true }));

    expect(navigations).toEqual([{ commands: ['..'], extras: expect.objectContaining({ queryParamsHandling: 'preserve' }) }]);
  });

  it('shows the server message when the change was refused (422) or the stock was busy (409 without current)', async () => {
    for (const [status, title] of [
      [422, 'אי אפשר לעבור מ"שולמה" ל"נמסרה".'],
      [409, 'המלאי של מוצר בהזמנה התעדכן באותו רגע. אפשר לנסות שוב.'],
    ] as const) {
      updateStatus = () => throwError(() => new ApiError(status, title, null, {}, null, null));
      buttons()[0].click();
      await fixture.whenStable();
      el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
      await fixture.whenStable();

      expect(el().querySelector('.message')?.textContent).toBe(title);
      expect(el().querySelector('app-order-action-form')).not.toBeNull();
      el().querySelector<HTMLButtonElement>('app-order-action-form .btn-outline')!.click();
      await fixture.whenStable();
    }
  });

  it('shows a server message about a field that is not on screen as the message itself', async () => {
    updateStatus = () =>
      throwError(
        () => new ApiError(400, 'שגיאה', null, { RowVersion: ['חסר RowVersion תקין. יש לטעון את ההזמנה מחדש.'] }, null, null),
      );

    buttons()[0].click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(el().querySelector('.message')?.textContent).toBe('חסר RowVersion תקין. יש לטעון את ההזמנה מחדש.');
  });

  it('moves the delivery date and records the refund through the order details', async () => {
    get = () =>
      of(
        orderDetails({
          status: 'DeliveryScheduled',
          deliveryDate: '2099-01-01',
          deliveryWindow: '08:00–12:00',
          allowedNextStatuses: [],
        }),
      );
    params.next(convertToParamMap({ id: '9' }));
    await fixture.whenStable();
    [...el().querySelectorAll<HTMLButtonElement>('.link')].find((b) => b.textContent?.includes('שינוי מועד'))!.click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(detailRequests.at(-1)).toEqual({
      rowVersion: 'rv1',
      deliveryDate: '2099-01-01',
      deliveryWindow: '08:00–12:00',
      refundedAmount: null,
      cancellationFee: null,
    });

    get = () =>
      of(orderDetails({ status: 'Cancelled', refund: { refundedAmount: 0, cancellationFee: 0, refundedAt: null }, allowedNextStatuses: [] }));
    params.next(convertToParamMap({ id: '10' }));
    await fixture.whenStable();
    [...el().querySelectorAll<HTMLButtonElement>('.link')].find((b) => b.textContent?.includes('עדכון ההחזר'))!.click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(detailRequests.at(-1)).toEqual(
      expect.objectContaining({ refundedAmount: 0, cancellationFee: 0, deliveryDate: null, deliveryWindow: null }),
    );
  });

  it('keeps notes that were typed and not saved when another change is saved', async () => {
    const notes = el().querySelector<HTMLTextAreaElement>('#internal-notes')!;
    notes.value = 'להתקשר לפני';
    notes.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    buttons()[0].click();
    await fixture.whenStable();
    el().querySelector('app-order-action-form form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(el().querySelector<HTMLTextAreaElement>('#internal-notes')!.value).toBe('להתקשר לפני');
  });

  it('asks before closing with notes that were not saved', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    const notes = el().querySelector<HTMLTextAreaElement>('#internal-notes')!;
    notes.value = 'טיוטה';
    notes.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    el().querySelector<HTMLButtonElement>('.close')!.click();
    expect(confirm).toHaveBeenCalled();
    expect(navigations).toEqual([]);

    confirm.mockReturnValue(true);
    el().querySelector<HTMLButtonElement>('.close')!.click();
    // The answer comes back as a promise (the in-page confirm window, D71).
    await fixture.whenStable();
    expect(navigations.length).toBe(1);
    confirm.mockRestore();
  });

  it('clears the previous order while another one loads', async () => {
    const slow = new Subject<AdminOrderDetails>();
    get = () => slow;

    params.next(convertToParamMap({ id: '11' }));
    await fixture.whenStable();

    expect(el().querySelector('h2')?.textContent?.trim()).toBe('הזמנה');
    expect(buttons()).toEqual([]);
    slow.next(orderDetails({ id: 11, orderNumber: 177011 }));
    await fixture.whenStable();
    expect(el().querySelector('h2')?.textContent?.trim()).toBe('הזמנה 177011');
  });

  it('says when the order does not exist', async () => {
    get = () => throwError(() => new ApiError(404, 'לא נמצאה', null, {}, null, null));

    params.next(convertToParamMap({ id: '99' }));
    await fixture.whenStable();

    expect(el().textContent).toContain('ההזמנה לא נמצאה.');
  });
});
