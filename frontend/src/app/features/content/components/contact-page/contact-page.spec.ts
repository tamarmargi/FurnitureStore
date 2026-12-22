import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LayoutState } from '../../../../core/layout/layout.state';
import { CreateLeadRequest } from '../../../../models/lead.model';
import { LeadsApiService } from '../../../../services/leads-api.service';
import { ContactPage } from './contact-page';

describe('ContactPage', () => {
  let fixture: ComponentFixture<ContactPage>;
  let requests: CreateLeadRequest[];
  const site = signal<{ address: string; phone: string; openingHours: string } | null>({
    address: 'הרצל 1, בני ברק',
    phone: '03-1234567',
    openingHours: 'א׳–ה׳ 10:00–20:00',
  });
  const el = () => fixture.nativeElement as HTMLElement;
  const field = (name: string) => el().querySelector<HTMLInputElement>(`[formcontrolname="${name}"]`)!;

  beforeEach(async () => {
    requests = [];
    site.set({ address: 'הרצל 1, בני ברק', phone: '03-1234567', openingHours: 'א׳–ה׳ 10:00–20:00' });
    TestBed.configureTestingModule({
      imports: [ContactPage],
      providers: [
        provideRouter([]),
        { provide: LayoutState, useValue: { site } },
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

  /** ממלא את הטופס ושולח. */
  async function send(): Promise<void> {
    for (const [name, value] of [['name', 'דנה'], ['phone', '0501234567'], ['message', 'שאלה']]) {
      field(name).value = value;
      field(name).dispatchEvent(new Event('input'));
    }
    field('consent').click();
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  it('shows the store details under their own heading beside the form, with call, Waze and the showroom page', () => {
    expect(el().querySelector('aside')?.getAttribute('aria-labelledby')).toBe('contact-details-title');
    expect(el().querySelector('#contact-details-title')?.textContent).toBe('פרטי החנות');
    expect(el().querySelector<HTMLAnchorElement>('a[href^="tel:"]')!.getAttribute('href')).toBe('tel:031234567');
    expect(el().querySelector<HTMLAnchorElement>('a[href^="https://waze.com"]')).not.toBeNull();
    expect(el().textContent).toContain('א׳–ה׳ 10:00–20:00');
    expect(el().querySelector<HTMLAnchorElement>('a[href="/store"]')?.textContent?.trim()).toBe('לעמוד אולם התצוגה');
    expect(el().querySelector('app-lead-form')).not.toBeNull();
  });

  it('sends a contact lead, then shows the thank-you with the focus on it, and a button for another message', async () => {
    await send();

    expect(requests[0].type).toBe('contact');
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
    expect(el().querySelector('a[href^="tel:"]')).toBeNull();
    expect(el().querySelector('a[href^="https://waze.com"]')).toBeNull();
    const details = el().querySelector('dl')!.textContent!;
    for (const label of ['טלפון', 'כתובת', 'שעות פתיחה']) expect(details).not.toContain(label);
    expect(el().querySelector('a[href="/store"]')).not.toBeNull();
  });
});
