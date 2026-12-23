import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { LayoutState } from '../../../../core/layout/layout.state';
import { ToastService } from '../../../../core/toast/toast.service';
import { Turnstile } from '../../../../core/turnstile/turnstile';
import { CreateLeadRequest } from '../../../../models/lead.model';
import { LeadsApiService } from '../../../../services/leads-api.service';
import { LEAD_SENT_MESSAGE, LeadForm, LeadFormType } from './lead-form';

describe('LeadForm', () => {
  let fixture: ComponentFixture<LeadForm>;
  let requests: CreateLeadRequest[];
  let respond: () => Observable<void>;
  let sent: number;
  const el = () => fixture.nativeElement as HTMLElement;
  const field = (name: string) =>
    el().querySelector<HTMLInputElement>(`[formcontrolname="${name}"]`)!;
  const errors = () => [...el().querySelectorAll('.error')].map((e) => e.textContent?.trim());
  const submitButton = () => el().querySelector<HTMLButtonElement>('button[type="submit"]')!;

  /** פותח טופס מהסוג שניתן. */
  async function open(type: LeadFormType): Promise<void> {
    fixture = TestBed.createComponent(LeadForm);
    fixture.componentRef.setInput('type', type);
    fixture.componentRef.setInput('productId', 42);
    fixture.componentRef.setInput('options', { צבע: 'אפור' });
    fixture.componentInstance.sent.subscribe(() => sent++);
    await fixture.whenStable();
  }

  /** ממלא שדה טקסט כמו הקלדה. */
  function type(name: string, value: string): void {
    field(name).value = value;
    field(name).dispatchEvent(new Event('input'));
  }

  /** שולח את הטופס ומחכה לעדכון המסך. */
  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  /** ממלא את השדות שחובה בשאלה (והטלפון, שאינו חובה). */
  function fillQuestion(): void {
    type('name', '  ישראל  ');
    type('phone', '050-1234567');
    type('email', ' israel@example.com ');
    type('message', 'מה זמן האספקה?');
    field('consent').click();
  }

  beforeEach(() => {
    requests = [];
    sent = 0;
    respond = () => of(undefined);
    TestBed.configureTestingModule({
      imports: [LeadForm],
      providers: [
        { provide: LayoutState, useValue: { pageLink: () => null } },
        {
          provide: LeadsApiService,
          useValue: {
            create: (r: CreateLeadRequest) => {
              requests.push(r);
              return respond();
            },
          },
        },
      ],
    });
  });

  it('shows what is missing and sends nothing', async () => {
    await open('question');

    await submit();

    expect(errors()).toEqual([
      'יש להזין שם.',
      'יש להזין מייל.',
      'יש לכתוב את השאלה.',
      'יש לאשר שימוש בפרטים לצורך יצירת קשר.',
    ]);
    expect(field('name').getAttribute('aria-invalid')).toBe('true');
    expect(requests).toEqual([]);
  });

  it('refuses a phone that is not Israeli, like the server', async () => {
    await open('question');
    fillQuestion();
    type('phone', '12345');

    await submit();

    expect(errors()).toEqual(['יש להזין מספר טלפון תקין.']);
    expect(requests).toEqual([]);
  });

  it('sends a question with the product choices, then says so and closes', async () => {
    await open('question');
    fillQuestion();

    await submit();

    expect(requests).toEqual([
      {
        type: 'question',
        productId: 42,
        options: { צבע: 'אפור' },
        name: 'ישראל',
        phone: '050-1234567',
        email: 'israel@example.com',
        message: 'מה זמן האספקה?',
        city: null,
        desiredDimensions: null,
        consent: true,
        turnstileToken: null,
      },
    ]);
    expect(TestBed.inject(ToastService).message()).toBe(LEAD_SENT_MESSAGE.question);
    expect(sent).toBe(1);
  });

  it('asks for the city on a quote request and sends the dimensions', async () => {
    await open('quote');
    type('name', 'ישראל');
    type('email', 'israel@example.com');
    field('consent').click();

    await submit();
    expect(errors()).toEqual(['יש להזין עיר.']);

    type('city', 'בית שמש');
    type('desiredDimensions', '160×200');
    await submit();

    expect(requests[0]).toMatchObject({
      type: 'quote',
      city: 'בית שמש',
      desiredDimensions: '160×200',
      message: null,
      email: 'israel@example.com',
      // No phone: it is optional (D71).
      phone: '',
    });
    expect(TestBed.inject(ToastService).message()).toBe(LEAD_SENT_MESSAGE.quote);
  });

  it('shows the server message next to its field', async () => {
    await open('question');
    fillQuestion();
    respond = () =>
      throwError(
        () => new ApiError(400, 'שגיאה', null, { Phone: ['יש להזין מספר טלפון תקין.'] }, null, null),
      );

    await submit();

    expect(errors()).toContain('יש להזין מספר טלפון תקין.');
    expect(field('phone').getAttribute('aria-invalid')).toBe('true');
    expect(sent).toBe(0);
  });

  it('shows a general refusal such as too many requests', async () => {
    await open('question');
    fillQuestion();
    respond = () => throwError(() => new ApiError(429, 'יותר מדי פניות. נסו שוב בעוד דקה.', null, {}, null, null));

    await submit();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('יותר מדי פניות');
  });

  it('waits for the spam check, then sends its token', async () => {
    await open('question');
    fillQuestion();
    const turnstile = fixture.debugElement.query(By.directive(Turnstile)).componentInstance as Turnstile;

    turnstile.status.emit('waiting');
    await fixture.whenStable();
    expect(submitButton().disabled).toBe(true);
    await submit();
    expect(requests).toEqual([]);

    turnstile.token.emit('token-1');
    turnstile.status.emit('ready');
    await fixture.whenStable();
    await submit();

    expect(requests[0].turnstileToken).toBe('token-1');
  });

  it('does not accept a name or city of spaces only, like the server', async () => {
    await open('quote');
    type('name', '   ');
    type('email', 'israel@example.com');
    type('city', '  ');
    field('consent').click();

    await submit();

    expect(errors()).toEqual(['יש להזין שם.', 'יש להזין עיר.']);
    expect(requests).toEqual([]);
  });

  it('shows a missing question as soon as the field is left', async () => {
    await open('question');

    field('message').dispatchEvent(new Event('blur'));
    await fixture.whenStable();

    expect(errors()).toEqual(['יש לכתוב את השאלה.']);
  });

  it('starts a new spam check after a refusal, since a token works once', async () => {
    await open('question');
    fillQuestion();
    const turnstile = fixture.debugElement.query(By.directive(Turnstile)).componentInstance as Turnstile;
    const reset = vi.spyOn(turnstile, 'reset');
    respond = () => throwError(() => new ApiError(429, 'יותר מדי פניות.', null, {}, null, null));

    await submit();

    expect(reset).toHaveBeenCalledTimes(1);
  });

  it('shows the general message when the server refuses something that has no field', async () => {
    await open('question');
    fillQuestion();
    respond = () =>
      throwError(() => new ApiError(400, 'הקלט אינו תקין.', null, { Options: ['הבחירות ארוכות מדי.'] }, null, null));

    await submit();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('הקלט אינו תקין.');
  });

  it('cannot be cancelled while sending, and tells the page', async () => {
    await open('question');
    fillQuestion();
    const states: boolean[] = [];
    fixture.componentInstance.sendingChange.subscribe((s) => states.push(s));
    const pending = new Subject<void>();
    respond = () => pending;

    await submit();
    expect(el().querySelector<HTMLButtonElement>('.cancel')!.disabled).toBe(true);

    pending.next();
    pending.complete();
    expect(states).toEqual([true, false]);
  });

  it('on the contact page: a message about no product, without the page choices, no cancel button and no short message', async () => {
    fixture = TestBed.createComponent(LeadForm);
    fixture.componentRef.setInput('type', 'contact');
    fixture.componentRef.setInput('options', { צבע: 'אפור' });
    fixture.componentRef.setInput('cancellable', false);
    fixture.componentRef.setInput('quiet', true);
    fixture.componentInstance.sent.subscribe(() => sent++);
    await fixture.whenStable();

    expect(el().textContent).toContain('ההודעה שלך');
    expect(el().querySelector('.cancel')).toBeNull();
    expect(submitButton().textContent?.trim()).toBe('שליחת הפנייה');
    await submit();
    expect(errors()).toContain('יש לכתוב הודעה.');

    type('name', 'דנה');
    type('email', 'dana@example.com');
    type('message', 'מתי אתם פתוחים בחג?');
    field('consent').click();
    await submit();

    expect(requests[0]).toMatchObject({
      type: 'contact',
      productId: null,
      options: null,
      email: 'dana@example.com',
      message: 'מתי אתם פתוחים בחג?',
      city: null,
    });
    expect(sent).toBe(1);
    expect(TestBed.inject(ToastService).message()).toBeNull();
  });

  it('asks for an email in every form, and takes no phone (D71)', async () => {
    for (const kind of ['question', 'quote', 'contact'] as const) {
      await open(kind);
      expect(field('email').getAttribute('aria-required')).toBe('true');
      expect(field('phone').hasAttribute('aria-required')).toBe(false);
      expect(el().querySelector(`label[for$="-phone"]`)?.textContent).toContain('לא חובה');
    }
  });

  it('links to the privacy page only when it has content (D73)', async () => {
    const pages = signal<string[]>([]);
    TestBed.overrideProvider(LayoutState, {
      useValue: { pageLink: (slug: string) => (pages().includes(slug) ? `/page/${slug}` : null) },
    });
    await open('question');
    const consent = () => el().querySelector('label:has([formcontrolname="consent"])')!;

    expect(consent().textContent).toContain('למדיניות הפרטיות');
    expect(consent().querySelector('a')).toBeNull();

    pages.set(['privacy']);
    await fixture.whenStable();
    expect(consent().querySelector('a')?.getAttribute('href')).toBe('/page/privacy');
  });
});
