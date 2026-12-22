import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ToastService } from '../../../../../core/toast/toast.service';
import { UpdateTopBarRequest } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { checkMessages, TopBarTab, toMessages } from './top-bar-tab';

describe('top bar helpers', () => {
  it('needs text in every message and a safe link', () => {
    expect(checkMessages([{ text: 'משלוח חינם', linkUrl: '', isActive: true }])).toBeNull();
    expect(checkMessages([{ text: ' ', linkUrl: '', isActive: true }])).toBe('חסר טקסט בהודעה 1.');
    expect(checkMessages([{ text: 'א', linkUrl: 'javascript:x', isActive: true }])).toContain('הקישור בהודעה 1');
  });

  it('trims the text and sends an empty link as none', () => {
    expect(toMessages([{ text: ' מבצע ', linkUrl: ' ', isActive: false }])).toEqual([
      { text: 'מבצע', linkUrl: null, isActive: false },
    ]);
  });
});

describe('TopBarTab', () => {
  let fixture: ComponentFixture<TopBarTab>;
  let sent: UpdateTopBarRequest[];
  const el = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) =>
    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim().startsWith(text))!;

  beforeEach(async () => {
    sent = [];
    TestBed.configureTestingModule({
      imports: [TopBarTab],
      providers: [
        {
          provide: AdminContentApiService,
          useValue: {
            getTopBar: () =>
              of({
                messages: [
                  { text: 'משלוח חינם מעל 2,000 ₪', linkUrl: null, isActive: true },
                  { text: 'מבצע ספות', linkUrl: '/sale', isActive: true },
                ],
                updatedAt: null,
                updatedBy: null,
                rowVersion: 't1',
              }),
            updateTopBar: (r: UpdateTopBarRequest) => {
              sent.push(r);
              return of({ messages: r.messages, updatedAt: '2026-12-22T08:00:00Z', updatedBy: 'מנהלת', rowVersion: 't2' });
            },
          },
        },
        { provide: ToastService, useValue: { show: () => {} } },
      ],
    });
    fixture = TestBed.createComponent(TopBarTab);
    await fixture.whenStable();
  });

  it('moves, hides and adds messages, and saves them all together in order', async () => {
    el().querySelector<HTMLButtonElement>('[aria-label="הזזת הודעה 2 למעלה"]')!.click();
    await fixture.whenStable();
    el().querySelectorAll<HTMLInputElement>('input[type="checkbox"]')[1].click();
    await fixture.whenStable();
    button('+ הודעה').click();
    await fixture.whenStable();
    const third = el().querySelectorAll<HTMLInputElement>('.text input')[2];
    third.value = 'חדש באולם';
    third.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([
      {
        messages: [
          { text: 'מבצע ספות', linkUrl: '/sale', isActive: true },
          { text: 'משלוח חינם מעל 2,000 ₪', linkUrl: null, isActive: false },
          { text: 'חדש באולם', linkUrl: null, isActive: true },
        ],
        rowVersion: 't1',
      },
    ]);
  });

  it('moves the focus with the moved message', async () => {
    el().querySelector<HTMLButtonElement>('[aria-label="הזזת הודעה 1 למטה"]')!.click();
    await fixture.whenStable();
    expect(document.activeElement?.getAttribute('aria-label')).toBe('הזזת הודעה 2 למעלה');
  });

  it('does not send a message without text', async () => {
    button('+ הודעה').click();
    await fixture.whenStable();
    button('שמירה').click();
    await fixture.whenStable();

    expect(sent).toEqual([]);
    expect(el().querySelector('.error')?.textContent).toBe('חסר טקסט בהודעה 3.');
  });
});
