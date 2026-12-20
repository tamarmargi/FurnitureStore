import { TestBed } from '@angular/core/testing';
import { of, Subject, throwError } from 'rxjs';
import { Suggestions } from '../../models/suggestion.model';
import { ProductsApiService } from '../../services/products-api.service';
import { SearchSuggestState, SUGGEST_DEBOUNCE_MS } from './search-suggest.state';

const SOFA: Suggestions = {
  products: [
    {
      id: 1,
      name: 'ספה דגם ונציה',
      slug: 'venice',
      imageUrl: null,
      price: 3990,
      isPriceOnRequest: false,
    },
  ],
  categories: [],
};

describe('SearchSuggestState', () => {
  let asked: string[];
  let respond: (q: string) => ReturnType<ProductsApiService['suggest']>;
  let state: SearchSuggestState;

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    respond = () => of(SOFA);
    TestBed.configureTestingModule({
      providers: [
        SearchSuggestState,
        {
          provide: ProductsApiService,
          useValue: {
            suggest: (q: string) => {
              asked.push(q);
              return respond(q);
            },
          },
        },
      ],
    });
    state = TestBed.inject(SearchSuggestState);
  });

  afterEach(() => vi.useRealTimers());

  it('asks once, 300 ms after the last keystroke, with the trimmed text', () => {
    state.type('ס');
    state.type('ספ');
    state.type('ספה ');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS - 1);
    expect(asked).toEqual([]);

    vi.advanceTimersByTime(1);

    expect(asked).toEqual(['ספה']);
    expect(state.suggestions()).toEqual(SOFA);
    expect(state.forText()).toBe('ספה');
  });

  it('does not ask for fewer than 2 characters, and clears the suggestions', () => {
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);
    state.type('ס');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    expect(asked).toEqual(['ספה']);
    expect(state.suggestions()).toBeNull();
  });

  it('does not ask again for the same text (distinctUntilChanged)', () => {
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);
    state.type('ספה ');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    expect(asked).toEqual(['ספה']);
  });

  it('cancels the older request when a newer text arrives (switchMap)', () => {
    const slow = new Subject<Suggestions>();
    respond = (q) => (q === 'ספ' ? slow : of(SOFA));

    state.type('ספ');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    expect(slow.observed).toBe(false);
    expect(state.forText()).toBe('ספה');
  });

  it('shows nothing when the server fails, and asks again for the same text', () => {
    let fail = true;
    respond = () => (fail ? throwError(() => new Error('down')) : of(SOFA));

    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);
    expect(state.suggestions()).toBeNull();
    expect(state.loading()).toBe(false);

    fail = false;
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    expect(asked).toEqual(['ספה', 'ספה']);
    expect(state.suggestions()).toEqual(SOFA);
  });

  it('forgets the suggestions on reset, so the same text is asked again', () => {
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    state.reset();
    expect(state.suggestions()).toBeNull();
    state.type('ספה');
    vi.advanceTimersByTime(SUGGEST_DEBOUNCE_MS);

    expect(asked).toEqual(['ספה', 'ספה']);
  });
});
