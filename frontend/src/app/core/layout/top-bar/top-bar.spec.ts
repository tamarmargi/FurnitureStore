import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TopBarMessage } from '../../../models/site.model';
import { ROTATE_MS, TopBar } from './top-bar';

const MESSAGES: TopBarMessage[] = [
  { text: 'עד 12 תשלומים', linkUrl: null },
  { text: 'אולם התצוגה פתוח בלי תיאום', linkUrl: '/store' },
];

describe('TopBar', () => {
  let fixture: ComponentFixture<TopBar>;

  /** מציג את הפס העליון עם ההודעות הנתונות וטלפון, ומחכה שהעמוד יתייצב. */
  async function render(messages: TopBarMessage[]) {
    TestBed.configureTestingModule({ imports: [TopBar], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(TopBar);
    fixture.componentRef.setInput('messages', messages);
    fixture.componentRef.setInput('phone', '03-1234567');
    await fixture.whenStable();
  }

  const text = () =>
    (fixture.nativeElement as HTMLElement).querySelector('.msg')?.textContent?.trim();
  const pauseButton = () =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.pause');

  // Only the rotation timer is faked: Angular's own scheduler (whenStable) keeps real timers.
  beforeEach(() => vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] }));
  afterEach(() => vi.useRealTimers());

  it('rotates to the next message every 6 seconds', async () => {
    await render(MESSAGES);
    expect(text()).toBe('עד 12 תשלומים');

    vi.advanceTimersByTime(ROTATE_MS);
    await fixture.whenStable();

    expect(text()).toBe('אולם התצוגה פתוח בלי תיאום');
  });

  it('stops rotating after the visitor presses pause', async () => {
    await render(MESSAGES);
    pauseButton()!.click();
    await fixture.whenStable();

    vi.advanceTimersByTime(ROTATE_MS * 2);
    await fixture.whenStable();

    expect(text()).toBe('עד 12 תשלומים');
    expect(pauseButton()!.getAttribute('aria-label')).toBe('הפעלת החלפת ההודעות');
  });

  it('does not rotate while the pointer is on the strip', async () => {
    await render(MESSAGES);
    (fixture.nativeElement as HTMLElement).dispatchEvent(new Event('mouseenter'));

    vi.advanceTimersByTime(ROTATE_MS);
    await fixture.whenStable();

    expect(text()).toBe('עד 12 תשלומים');
  });

  it('shows no pause button for a single message, and a phone link', async () => {
    await render([MESSAGES[0]]);

    expect(pauseButton()).toBeNull();
    const phone = (fixture.nativeElement as HTMLElement).querySelector('a[href^="tel:"]');
    expect(phone?.getAttribute('href')).toBe('tel:031234567');
  });
});
