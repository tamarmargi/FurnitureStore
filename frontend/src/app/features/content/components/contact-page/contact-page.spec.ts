import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LayoutState } from '../../../../core/layout/layout.state';
import { CreateLeadRequest } from '../../../../models/lead.model';
import { LeadsApiService } from '../../../../services/leads-api.service';
import { ContactPage } from './contact-page';

/** פרטי חנות מלאים לבדיקה. */
const FILLED = {
  address: 'הרצל 1, בני ברק',
  phone: '03-1234567',
  email: 'shop@example.com',
  openingHours: 'א׳–ה׳ 10:00–20:00',
};

describe('ContactPage', () => {
  let fixture: ComponentFixture<ContactPage>;
  let requests: CreateLeadRequest[];
  const site = signal<{ address: string; phone: string; email?: string; openingHours: string } | null>(FILLED);
  const el = () => fixture.nativeElement as HTMLElement;
  const field = (name: string) => el().querySelector<HTMLInputElement>(`[formcontrolname="${name}"]`)!;

  beforeEach(async () => {
    requests = [];
    site.set(FILLED);
    TestBed.configureTestingModule({
      imports: [ContactPage],
      providers: [
        provideRouter([]),
        { provide: LayoutState, useValue: { site, pageLink: () => null } },
        {
          provide: LeadsApiService,
          useValue: {
            create: (r: CreateLeadRequest) => {
              requests.push(r);
              return of(undefined);
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ContactPage);
    await fixture.whenStable();
  });

  /** ממלא את הטופס (בלי טלפון, שאינו חובה) ושולח. */
  async function send(): Promise<void> {
    for (const [name, value] of [['name', 'דנה'], ['email', 'dana@example.com'], ['message', 'שאלה']]) {
      field(name).value = value;
      field(name).dispatchEvent(new Event('input'));
    }
    field('consent').click();
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  it('shows only the address, phone and email under their own heading, and the showroom link (D71)', () => {
    expect(el().querySelector('aside')?.getAttribute('aria-labelledby')).toBe('contact-details-title');
    expect(el().querySelector('#contact-details-title')?.textContent).toBe('פרטי החנות');
    const labels = [...el().querySelectorAll('dl dt')].map((d) => d.textContent?.trim());
    expect(labels).toEqual(['כתובת', 'טלפון', 'מייל']);
    expect(el().querySelector<HTMLAnchorElement>('a[href^="tel:"]')!.getAttribute('href')).toBe('tel:031234567');
    expect(el().querySelector<HTMLAnchorElement>('a[href^="mailto:"]')!.textContent).toBe('shop@example.com');
    // No opening hours, no Waze and no icons.
    expect(el().textContent).not.toContain('10:00');
    expect(el().querySelector('a[href^="https://waze.com"]')).toBeNull();
    expect(el().querySelector('aside app-icon')).toBeNull();
    expect(el().querySelector<HTMLAnchorElement>('a[href="/store"]')?.textContent?.trim()).toBe('לעמוד אולם התצוגה');
    expect(el().querySelector('app-lead-form')).not.toBeNull();
  });

  it('sends a contact lead, then shows the thank-you with the focus on it, and a button for another message', async () => {
    await send();

    expect(requests[0]).toMatchObject({ type: 'contact', email: 'dana@example.com', phone: '' });
    const thanks = el().querySelector<HTMLElement>('.thanks')!;
    expect(el().querySelector('#contact-form-title')?.textContent).toBe('תודה!');
    expect(thanks.textContent).toContain('הפנייה נשלחה, נחזור אליך בהקדם.');
    expect(document.activeElement).toBe(thanks);
    expect(el().querySelector('app-lead-form')).toBeNull();

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === 'שליחת פנייה נוספת')!.click();
    await fixture.whenStable();
    expect(field('name').value).toBe('');
    expect(document.activeElement).toBe(field('name'));
  });

  it('leaves out details the owner has not filled yet', async () => {
    site.set({ address: '', phone: '', openingHours: '' });
    await fixture.whenStable();
    expect(el().querySelectorAll('dl dt').length).toBe(0);
    expect(el().querySelector('a[href="/store"]')).not.toBeNull();
  });
});
