import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Banner } from '../../../../models/site.model';
import { HeroCarousel, SLIDE_MS } from './hero-carousel';

/** באנר לבדיקה. */
function banner(id: number, overrides: Partial<Banner> = {}): Banner {
  return {
    id,
    title: `באנר ${id}`,
    text: null,
    buttonText: null,
    linkUrl: null,
    desktopImageUrl: `/media/b${id}-d.webp`,
    mobileImageUrl: `/media/b${id}-m.webp`,
    ...overrides,
  };
}

describe('HeroCarousel', () => {
  let fixture: ComponentFixture<HeroCarousel>;
  const el = () => fixture.nativeElement as HTMLElement;
  const shown = () => el().querySelector('.slide.on h2')?.textContent;
  const button = (label: string) =>
    el().querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`)!;

  /** יוצר את הבאנרים שניתנו. */
  async function create(banners: Banner[]): Promise<void> {
    TestBed.configureTestingModule({ imports: [HeroCarousel], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(HeroCarousel);
    fixture.componentRef.setInput('banners', banners);
    await fixture.whenStable();
  }

  afterEach(() => vi.useRealTimers());

  it('shows the welcome picture when there are no banners yet', async () => {
    await create([]);

    expect(shown()).toBe('גימור מושלם לבית');
    expect(el().querySelector('.controls')).toBeNull();
  });

  it('shows one banner still, without controls', async () => {
    await create([banner(1)]);

    expect(shown()).toBe('באנר 1');
    expect(el().querySelector('.controls')).toBeNull();
  });

  it('moves with the arrows and the dots, and the hidden banners cannot be reached', async () => {
    await create([banner(1), banner(2), banner(3)]);

    button('לבאנר הבא').click();
    await fixture.whenStable();
    expect(shown()).toBe('באנר 2');

    button('לבאנר הקודם').click();
    button('לבאנר הקודם').click();
    await fixture.whenStable();
    expect(shown()).toBe('באנר 3');

    button('באנר 1').click();
    await fixture.whenStable();
    expect(shown()).toBe('באנר 1');
    const hidden = el().querySelectorAll('.slide:not(.on)');
    expect([...hidden].every((s) => s.hasAttribute('inert') && s.getAttribute('aria-hidden') === 'true')).toBe(true);
  });

  it('changes by itself every few seconds, and stops with the pause button', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    await create([banner(1), banner(2)]);

    vi.advanceTimersByTime(SLIDE_MS);
    await fixture.whenStable();
    expect(shown()).toBe('באנר 2');

    button('עצירת החלפת הבאנרים').click();
    vi.advanceTimersByTime(SLIDE_MS * 2);
    await fixture.whenStable();
    expect(shown()).toBe('באנר 2');
    expect(button('הפעלת החלפת הבאנרים')).not.toBeNull();
  });

  it('puts the pause button first for the keyboard, and is quiet while it changes by itself', async () => {
    await create([banner(1), banner(2)]);

    expect(el().querySelector('button')?.getAttribute('aria-label')).toBe('עצירת החלפת הבאנרים');
    expect(el().querySelector('.slides')?.getAttribute('aria-live')).toBe('off');

    button('עצירת החלפת הבאנרים').click();
    await fixture.whenStable();
    expect(el().querySelector('.slides')?.getAttribute('aria-live')).toBe('polite');
  });

  it('waits while the mouse is on it', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    await create([banner(1), banner(2)]);

    el().querySelector('.hero')!.dispatchEvent(new MouseEvent('mouseenter'));
    vi.advanceTimersByTime(SLIDE_MS);
    await fixture.whenStable();

    expect(shown()).toBe('באנר 1');
  });

  it('links inside the site (keeping the query and anchor) and outside safely', async () => {
    await create([
      banner(1, { linkUrl: '/sale?sort=price#top', buttonText: 'למבצעים' }),
      banner(2, { linkUrl: 'https://example.com/a' }),
    ]);

    const links = el().querySelectorAll<HTMLAnchorElement>('.slide a');
    expect(links[0].getAttribute('href')).toBe('/sale?sort=price#top');
    expect(links[0].textContent?.trim()).toBe('למבצעים');
    expect(links[1].getAttribute('rel')).toBe('noopener');
    expect(links[1].textContent?.trim()).toBe('לפרטים');
  });
});
