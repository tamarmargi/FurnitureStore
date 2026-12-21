import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AdminOrderDetails } from '../../../../../models/admin-order.model';
import { orderDetails } from '../../admin-order.fixtures';
import { todayInIsrael } from '../../order-labels';
import { OrderAction, OrderActionForm, OrderActionValues } from './order-action-form';

describe('OrderActionForm', () => {
  let fixture: ComponentFixture<OrderActionForm>;
  let sent: OrderActionValues[];
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את הטופס לפעולה ולהזמנה הנתונות. */
  async function open(
    action: OrderAction,
    order: AdminOrderDetails = orderDetails(),
    windows: string[] | null = ['08:00–12:00', '12:00–16:00'],
  ): Promise<void> {
    TestBed.configureTestingModule({ imports: [OrderActionForm] });
    fixture = TestBed.createComponent(OrderActionForm);
    fixture.componentRef.setInput('order', order);
    fixture.componentRef.setInput('action', action);
    fixture.componentRef.setInput('windows', windows);
    fixture.componentInstance.submitted.subscribe((v) => sent.push(v));
    await fixture.whenStable();
  }

  /** ממלא שדה כמו הקלדה. */
  function type(selector: string, value: string): void {
    const field = el().querySelector<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event(field instanceof HTMLSelectElement ? 'change' : 'input'));
  }

  /** שולח את הטופס. */
  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  const errors = () => [...el().querySelectorAll('.error')].map((e) => e.textContent?.trim());

  beforeEach(() => (sent = []));

  it('moves to production with an optional note only', async () => {
    await open({ kind: 'status', target: 'InProduction' });

    expect(el().querySelector('input[type="date"]')).toBeNull();
    await submit();

    expect(sent).toEqual([
      { note: null, deliveryDate: null, deliveryWindow: null, refundedAmount: null, cancellationFee: null },
    ]);
  });

  it('asks for a date from today and a time window when scheduling the delivery', async () => {
    await open({ kind: 'status', target: 'DeliveryScheduled' });
    await submit();
    expect(errors()).toEqual(['יש לבחור תאריך הובלה.', 'יש לבחור חלון שעות.']);

    type('input[type="date"]', '2020-01-01');
    await submit();
    expect(errors()[0]).toBe('תאריך ההובלה כבר עבר.');

    type('input[type="date"]', todayInIsrael());
    type('select', '12:00–16:00');
    await submit();
    expect(sent[0]).toEqual(
      expect.objectContaining({ deliveryDate: todayInIsrael(), deliveryWindow: '12:00–16:00' }),
    );
  });

  it('says the delivery cannot be scheduled while no time windows are set', async () => {
    await open({ kind: 'status', target: 'DeliveryScheduled' }, orderDetails(), []);

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('עוד לא הוגדרו חלונות שעות');
    expect(el().querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);
  });

  it('requires a note and, for a paid order, the refunded amount when cancelling', async () => {
    await open({ kind: 'status', target: 'Cancelled' });
    await submit();
    expect(errors()).toEqual([
      'יש לכתוב את סכום ההחזר (0 אם לא הוחזר כסף).',
      'בביטול או בהחזרה יש לכתוב הערה, למשל איך בוצע ההחזר הכספי.',
    ]);

    type('input[formControlName="refundedAmount"]', '4000');
    type('input[formControlName="cancellationFee"]', '600');
    type('textarea', 'הוחזר בנדרים פלוס');
    await submit();
    expect(el().textContent).toContain('גבוהים מסכום ההזמנה');
    expect(sent).toEqual([]);

    type('input[formControlName="cancellationFee"]', '500');
    await submit();
    expect(sent).toEqual([
      { note: 'הוחזר בנדרים פלוס', deliveryDate: null, deliveryWindow: null, refundedAmount: 4000, cancellationFee: 500 },
    ]);
  });

  it('does not ask for a refund when cancelling an order that was never paid', async () => {
    await open({ kind: 'status', target: 'Cancelled' }, orderDetails({ status: 'PendingPayment', paidAt: null }));

    expect(el().querySelector('input[type="number"]')).toBeNull();
  });

  it('starts the refund form from the refund already recorded', async () => {
    await open(
      { kind: 'refund' },
      orderDetails({ status: 'Cancelled', refund: { refundedAmount: 1000, cancellationFee: 200, refundedAt: null } }),
    );

    await submit();

    expect(sent[0]).toEqual(expect.objectContaining({ refundedAmount: 1000, cancellationFee: 200, note: null }));
  });

  it('shows the server message under its field', async () => {
    await open({ kind: 'status', target: 'DeliveryScheduled' });

    fixture.componentRef.setInput('serverErrors', { deliveryWindow: 'יש לבחור חלון שעות מהרשימה.' });
    await fixture.whenStable();

    expect(errors()).toContain('יש לבחור חלון שעות מהרשימה.');
  });
});
