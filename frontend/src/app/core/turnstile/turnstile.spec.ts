import { TestBed } from '@angular/core/testing';
import { Turnstile, TURNSTILE_TIMEOUT_MS, TurnstileStatus } from './turnstile';
import { TurnstileApi, TurnstileLoader, TurnstileOptions } from './turnstile-loader.service';
import { TURNSTILE_SITE_KEY } from './turnstile-site-key';

describe('Turnstile', () => {
  let statuses: TurnstileStatus[];
  let tokens: (string | null)[];
  let rendered: TurnstileOptions | null;
  let removed: string[];
  let load: () => Promise<TurnstileApi>;

  const api: TurnstileApi = {
    render: (_el, options) => {
      rendered = options;
      return 'w1';
    },
    reset: () => undefined,
    remove: (id) => removed.push(id),
  };

  let loader: { unreachable: boolean; load: () => Promise<TurnstileApi> };

  /** יוצר את הבדיקה עם המפתח שניתן ומחכה שתתחיל. */
  async function create(siteKey: string, stable = true) {
    TestBed.configureTestingModule({
      providers: [
        { provide: TURNSTILE_SITE_KEY, useValue: siteKey },
        { provide: TurnstileLoader, useValue: loader },
      ],
    });
    const fixture = TestBed.createComponent(Turnstile);
    fixture.componentInstance.status.subscribe((s) => statuses.push(s));
    fixture.componentInstance.token.subscribe((t) => tokens.push(t));
    // With fake timers whenStable would wait for ever; detectChanges also runs the after-render start.
    if (stable) await fixture.whenStable();
    else fixture.detectChanges();
    await Promise.resolve();
    return fixture;
  }

  beforeEach(() => {
    statuses = [];
    tokens = [];
    rendered = null;
    removed = [];
    load = () => Promise.resolve(api);
    loader = { unreachable: false, load: () => load() };
  });

  afterEach(() => vi.useRealTimers());

  it('does nothing without a site key', async () => {
    await create('');

    expect(statuses).toEqual(['off']);
    expect(rendered).toBeNull();
  });

  it('renders the check in Hebrew and reports the token', async () => {
    await create('site-key');
    expect(statuses).toEqual(['waiting']);
    expect(rendered?.sitekey).toBe('site-key');
    expect(rendered?.language).toBe('he');

    rendered!.callback('token-1');

    expect(tokens).toEqual(['token-1']);
    expect(statuses).toEqual(['waiting', 'ready']);
  });

  it('lets the form send without a token when Cloudflare cannot be loaded', async () => {
    load = () => Promise.reject(new Error('blocked'));

    await create('site-key');

    expect(statuses.at(-1)).toBe('failed');
  });

  it('stops waiting after the timeout', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    load = () => new Promise(() => undefined);

    await create('site-key', false);
    vi.advanceTimersByTime(TURNSTILE_TIMEOUT_MS);

    expect(statuses).toEqual(['waiting', 'failed']);
  });

  it('does not wait again on the next form once Cloudflare did not answer', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    load = () => new Promise(() => undefined);
    await create('site-key', false);
    vi.advanceTimersByTime(TURNSTILE_TIMEOUT_MS);

    expect(loader.unreachable).toBe(true);
  });

  it('skips straight to sending without the check when Cloudflare is known to be unreachable', async () => {
    TestBed.configureTestingModule({
      providers: [
        { provide: TURNSTILE_SITE_KEY, useValue: 'site-key' },
        { provide: TurnstileLoader, useValue: { unreachable: true, load: () => load() } },
      ],
    });
    const fixture = TestBed.createComponent(Turnstile);
    fixture.componentInstance.status.subscribe((s) => statuses.push(s));
    await fixture.whenStable();

    expect(statuses).toEqual(['failed']);
    expect(rendered).toBeNull();
  });

  it('removes the check when the form closes', async () => {
    const fixture = await create('site-key');

    fixture.destroy();

    expect(removed).toEqual(['w1']);
  });
});
