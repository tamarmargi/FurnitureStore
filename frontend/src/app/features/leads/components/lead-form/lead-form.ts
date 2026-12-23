import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  input,
  isDevMode,
  OnInit,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Subscription } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { LayoutState } from '../../../../core/layout/layout.state';
import { ToastService } from '../../../../core/toast/toast.service';
import { Turnstile, TurnstileStatus } from '../../../../core/turnstile/turnstile';
import { CreateLeadRequest } from '../../../../models/lead.model';
import { LeadsApiService } from '../../../../services/leads-api.service';
import { emailLike, formFieldOf, israeliPhone, notBlank } from '../../../../shared/validators';

/** The forms on the product page: a question on any product (F10) or a quote request for a made-to-order one (F11). */
export type ProductLeadType = 'question' | 'quote';

/** Every form: the product page's two, and the contact page's (F24, D68), which is about no product. */
export type LeadFormType = ProductLeadType | 'contact';

/** Field lengths, the same as the server's (CreateLeadRequestValidator). */
export const LEAD_LIMITS = {
  name: 200,
  email: 256,
  message: 2000,
  city: 100,
  dimensions: 200,
} as const;

/** What the customer sees after sending (D53, D68). */
export const LEAD_SENT_MESSAGE: Record<LeadFormType, string> = {
  question: 'השאלה נשלחה, נחזור אליך בהקדם.',
  quote: 'הבקשה להצעת מחיר נשלחה, נחזור אליך בהקדם.',
  contact: 'הפנייה נשלחה, נחזור אליך בהקדם.',
};

type FieldName = 'name' | 'phone' | 'email' | 'message' | 'city' | 'desiredDimensions' | 'consent';

/** Numbers the forms on the page, for unique field ids. */
let nextFormId = 0;

/**
 * The lead form (T-25, F10, F11, F24, D53, D68, D71): name, email and the consent box (never ticked in advance) always,
 * and an optional phone; a question adds the question, a quote request the city, the desired dimensions and notes, and
 * the contact page's form the message (no product). On the product page the product's current
 * choices go with it. Checked here as on the server, and the server's own messages per field are shown too. After
 * sending, a short message appears (unless the page shows its own) and the page decides what follows. The Turnstile
 * check (F39) runs in the background when the store has a site key.
 */
@Component({
  selector: 'app-lead-form',
  imports: [ReactiveFormsModule, Turnstile],
  templateUrl: './lead-form.html',
  styleUrl: './lead-form.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LeadForm implements OnInit {
  private readonly api = inject(LeadsApiService);
  private readonly layout = inject(LayoutState);
  private readonly toast = inject(ToastService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly turnstile = viewChild(Turnstile);
  private sending$: Subscription | null = null;

  readonly type = input.required<LeadFormType>();
  /** The product asked about: required for a question or a quote (the server refuses them without it); null on the contact page. */
  readonly productId = input<number | null>(null);
  /** Shows a "ביטול" button (the product page closes the form with it). */
  readonly cancellable = input(true);
  /** The page shows its own thank-you, so no short message pops up. */
  readonly quiet = input(false);
  /** The choices on the product page ("צבע": "אפור"), for the store's email. */
  readonly options = input<Record<string, string>>({});
  readonly sent = output<void>();
  readonly cancelled = output<void>();
  /** A request is on its way: the page keeps the form open until it answers (no lost or doubled lead). */
  readonly sendingChange = output<boolean>();

  protected readonly id = `lead-${nextFormId++}`;
  protected readonly limits = LEAD_LIMITS;
  /** The privacy page, linked only when it has content (D73). */
  protected readonly privacyLink = computed(() => this.layout.pageLink('privacy'));
  protected readonly sending = signal(false);
  protected readonly submitted = signal(false);
  protected readonly serverErrors = signal<Partial<Record<FieldName, string>>>({});
  protected readonly formError = signal<string | null>(null);
  protected readonly turnstileStatus = signal<TurnstileStatus>('off');
  private turnstileToken: string | null = null;

  protected readonly isQuote = computed(() => this.type() === 'quote');
  protected readonly submitLabel = computed(() => {
    if (this.sending()) return 'שולח…';
    if (this.turnstileStatus() === 'waiting') return 'רגע…';
    if (this.type() === 'contact') return 'שליחת הפנייה';
    return this.isQuote() ? 'שלחו לי הצעת מחיר' : 'שליחת השאלה';
  });

  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [notBlank, Validators.maxLength(LEAD_LIMITS.name)]],
    phone: ['', [israeliPhone]],
    email: ['', [notBlank, emailLike, Validators.maxLength(LEAD_LIMITS.email)]],
    message: ['', [Validators.maxLength(LEAD_LIMITS.message)]],
    city: ['', [Validators.maxLength(LEAD_LIMITS.city)]],
    desiredDimensions: ['', [Validators.maxLength(LEAD_LIMITS.dimensions)]],
    consent: [false, [Validators.requiredTrue]],
  });

  /** מבטל שליחה שעוד בדרך כשהטופס נסגר. */
  constructor() {
    inject(DestroyRef).onDestroy(() => this.sending$?.unsubscribe());
  }

  /** קובע את שדות החובה לפי סוג הטופס (ומזהיר בפיתוח כששאלה או הצעת מחיר נבנו בלי מוצר). */
  ngOnInit(): void {
    if (isDevMode() && this.type() !== 'contact' && this.productId() === null) {
      console.error(`app-lead-form: a "${this.type()}" form needs [productId].`);
    }
    this.applyTypeRules();
  }

  /** הודעת השגיאה של שדה: של השרת אם יש, אחרת של הבדיקה כאן (רק אחרי ניסיון שליחה או יציאה מהשדה). */
  protected errorOf(field: FieldName): string | null {
    const server = this.serverErrors()[field];
    if (server) return server;
    const control = this.form.controls[field];
    if (!control.errors || !(control.touched || this.submitted())) return null;
    switch (field) {
      case 'name':
        return control.errors['required'] ? 'יש להזין שם.' : 'השם ארוך מדי.';
      case 'phone':
        return 'יש להזין מספר טלפון תקין.';
      case 'email':
        if (control.errors['required']) return 'יש להזין מייל.';
        return control.errors['email'] ? 'כתובת המייל אינה תקינה.' : 'כתובת המייל ארוכה מדי.';
      case 'message':
        if (control.errors['required']) {
          return this.isQuote() ? 'יש לכתוב הערה.' : this.type() === 'contact' ? 'יש לכתוב הודעה.' : 'יש לכתוב את השאלה.';
        }
        return `הטקסט ארוך מדי (עד ${LEAD_LIMITS.message} תווים).`;
      case 'city':
        return control.errors['required'] ? 'יש להזין עיר.' : 'שם העיר ארוך מדי.';
      case 'desiredDimensions':
        return `המידות ארוכות מדי (עד ${LEAD_LIMITS.dimensions} תווים).`;
      case 'consent':
        return 'יש לאשר שימוש בפרטים לצורך יצירת קשר.';
    }
  }

  /** מוחק את הודעת השרת על שדה כשהלקוח משנה אותו. */
  protected edited(field: FieldName): void {
    if (!this.serverErrors()[field]) return;
    this.serverErrors.update((errors) => ({ ...errors, [field]: undefined }));
  }

  /** שומר את מצב בדיקת Turnstile. */
  protected onTurnstileStatus(status: TurnstileStatus): void {
    this.turnstileStatus.set(status);
  }

  /** שומר את הטוקן של Turnstile (null כשפג או נכשל). */
  protected onTurnstileToken(token: string | null): void {
    this.turnstileToken = token;
  }

  /** בודק את הטופס, ואם תקין שולח; אחרת מעביר את הפוקוס לשדה הראשון עם שגיאה. */
  protected submit(): void {
    if (this.sending() || this.turnstileStatus() === 'waiting') return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.focusFirstError();
      return;
    }
    this.send();
  }

  /** השדה שחובה לפי הסוג: השאלה בשאלה ובצור קשר (ההודעה), העיר בהצעת מחיר. */
  private applyTypeRules(): void {
    const { message, city } = this.form.controls;
    const quote = this.isQuote();
    message.setValidators(
      quote
        ? [Validators.maxLength(LEAD_LIMITS.message)]
        : [notBlank, Validators.maxLength(LEAD_LIMITS.message)],
    );
    city.setValidators(
      quote
        ? [notBlank, Validators.maxLength(LEAD_LIMITS.city)]
        : [Validators.maxLength(LEAD_LIMITS.city)],
    );
    message.updateValueAndValidity();
    city.updateValueAndValidity();
  }

  /** שולח לשרת. בהצלחה: הודעה קצרה וסגירת הטופס; בסירוב: הודעות השרת ליד השדות, ובדיקת Turnstile חדשה. */
  private send(): void {
    const v = this.form.getRawValue();
    const quote = this.isQuote();
    const options = this.options();
    const request: CreateLeadRequest = {
      type: this.type(),
      productId: this.type() === 'contact' ? null : this.productId(),
      options: this.type() !== 'contact' && Object.keys(options).length ? options : null,
      name: v.name.trim(),
      phone: v.phone.trim(),
      email: v.email.trim(),
      message: v.message.trim() || null,
      city: quote ? v.city.trim() : null,
      desiredDimensions: quote ? v.desiredDimensions.trim() || null : null,
      consent: v.consent,
      turnstileToken: this.turnstileToken,
    };
    this.setSending(true);
    this.formError.set(null);
    this.serverErrors.set({});
    this.sending$ = this.api.create(request).subscribe({
      next: () => {
        this.setSending(false);
        if (!this.quiet()) this.toast.show(LEAD_SENT_MESSAGE[this.type()]);
        this.sent.emit();
      },
      error: (error: unknown) => {
        this.setSending(false);
        // A Turnstile token is good for one use only.
        this.turnstile()?.reset();
        this.showServerError(error);
      },
    });
  }

  /** מסמן שליחה בדרך ומודיע לעמוד. */
  private setSending(sending: boolean): void {
    this.sending.set(sending);
    this.sendingChange.emit(sending);
  }

  /** מציג את סירוב השרת: הודעה לכל שדה שהשרת ציין, והודעה כללית (למשל יותר מדי פניות). */
  private showServerError(error: unknown): void {
    if (!(error instanceof ApiError)) {
      this.formError.set('לא הצלחנו לשלוח. נסו שוב.');
      return;
    }
    const byField: Partial<Record<FieldName, string>> = {};
    for (const [key, messages] of Object.entries(error.errors)) {
      const field = formFieldOf(key) as FieldName;
      if (field in this.form.controls && messages[0]) byField[field] = messages[0];
    }
    this.serverErrors.set(byField);
    this.formError.set(
      Object.keys(byField).length ? 'יש לתקן את השדות המסומנים.' : error.title,
    );
    if (Object.keys(byField).length) this.focusFirstError();
  }

  /** מעביר את הפוקוס לשדה הראשון שיש לו שגיאה, אחרי שההודעות הוצגו. */
  private focusFirstError(): void {
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(),
      { injector: this.injector },
    );
  }
}
