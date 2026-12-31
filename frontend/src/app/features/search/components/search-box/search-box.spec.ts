import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { of } from 'rxjs';
import { Suggestions } from '../../../../models/suggestion.model';
import { ProductsApiService } from '../../../../services/products-api.service';
import { SUGGEST_DEBOUNCE_MS } from '../../search-suggest.state';
import { SearchBox } from './search-box';

const RESULTS: Suggestions = {
  categories: [{ id: 7, name: 'ספות', path: 'living-room/sofas' }],
  products: [
    {
      id: 1,
      name: 'ספה דגם ונציה',
      slug: 'venice',
      imageUrl: null,
      price: 3990,
      isPriceOnRequest: false,
    },
    {
      id: 2,
      name: 'ספה בהזמנה',
      slug: 'custom',
      imageUrl: null,
      price: null,
      isPriceOnRequest: true,
    },
  ],
};

describe('SearchBox', () => {
  let fixture: ComponentFixture<SearchBox>;
  let navigateByUrl: ReturnType<typeof vi.spyOn>;
  let navigate: ReturnType<typeof vi.spyOn>;
  const input = () =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('input')!;
  const options = () => [
    ...(fixture.nativeElement as HTMLElement).querySelectorAll('[role=option]'),
  ];

  /** מקליד בשדה, מחכה להמתנה של ההשלמה, ומחכה שהרכיב יתעדכן. */
  async function typeText(text: string) {
    input().value = text;
    input().dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);
    await fixture.whenStable();
  }

  /** לוחץ מקש בשדה. */
  async function press(key: string) {
    input().dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
    await fixture.whenStable();
  }

  let results: Suggestions;

  beforeEach(async () => {
    results = RESULTS;
    // Only RxJS's timer and clock are faked (debounceTime uses setInterval and Date.now); Angular's scheduler keeps
    // real timers.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    TestBed.configureTestingModule({
      imports: [SearchBox],
      providers: [
        provideRouter([]),
        { provide: ProductsApiService, useValue: { suggest: () => of(results) } },
      ],
    });
    const router = TestBed.inject(Router);
    navigateByUrl = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(SearchBox);
    await fixture.whenStable();
  });

  afterEach(() => vi.useRealTimers());

  it('lists matching categories, products with their price, and "all results"', async () => {
    await typeText('ספה');

    expect(input().getAttribute('aria-expanded')).toBe('true');
    const text = (o: Element, selector: string) =>
      o.querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();
    expect(options().map((o) => text(o, '.label'))).toEqual([
      'ספות',
      'ספה דגם ונציה',
      'ספה בהזמנה',
      'לכל התוצאות עבור "ספה" ←',
    ]);
    expect(options().map((o) => text(o, '.price') ?? text(o, '.hint'))).toEqual([
      'קטגוריה',
      '3,990 ₪',
      'מחיר לפי הצעה',
      undefined,
    ]);
  });

  it('offers "all results" for the corrected search when the text had a typo', async () => {
    results = { ...RESULTS, categories: [], correctedQuery: 'ונציה' };
    await typeText('וציה');

    expect(options().at(-1)?.textContent).toContain('לכל התוצאות עבור "ונציה"');
    expect(fixture.nativeElement.querySelector('[aria-live]').textContent).toContain('מציגים הצעות עבור "ונציה"');
  });

  it('moves through the list with the arrows and opens the highlighted product with Enter', async () => {
    await typeText('ספה');

    await press('ArrowDown');
    await press('ArrowDown');

    expect(input().getAttribute('aria-activedescendant')).toBe('sb-p1');
    await press('Enter');
    expect(navigateByUrl).toHaveBeenCalledWith('/product/venice');
  });

  it('searches with Enter when nothing is highlighted, and closes with Escape', async () => {
    await typeText('ספה');
    await press('Escape');
    expect(input().getAttribute('aria-expanded')).toBe('false');

    await press('Enter');

    expect(navigate).toHaveBeenCalledWith(['/search'], { queryParams: { q: 'ספה' } });
  });

  it('shows no list for a single character', async () => {
    await typeText('ס');

    expect(input().getAttribute('aria-expanded')).toBe('false');
  });

  it('shows no suggestions that belong to another text', async () => {
    await typeText('ספה');
    input().value = 'כיסא';
    input().dispatchEvent(new Event('input'));
    await fixture.whenStable();

    expect(input().getAttribute('aria-expanded')).toBe('false');
  });
});
