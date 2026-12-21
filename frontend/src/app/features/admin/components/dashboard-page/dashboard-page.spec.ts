import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { DashboardStats } from '../../../../models/admin-dashboard.model';
import { AdminDashboardApiService } from '../../../../services/admin-dashboard-api.service';
import { cardsOf, DASHBOARD_REFRESH_MS, DashboardPage } from './dashboard-page';

const STATS: DashboardStats = {
  paidToday: 3,
  monthRevenue: 48250,
  awaitingScheduling: 5,
  deliveriesToday: 2,
  newLeads: 4,
  paymentsNeedingAttention: 1,
  outOfStockProducts: 0,
  calculatedAt: '2026-12-21T12:05:00Z',
};

describe('cardsOf', () => {
  it('shows every number, the revenue in shekels, and marks what waits for the admin', () => {
    const cards = cardsOf(STATS);

    expect(cards.map((c) => [c.label, c.value, c.alert])).toEqual([
      ['הזמנות ששולמו היום', '3', false],
      ['הכנסות החודש', '48,250 ₪', false],
      ['ממתינות לתיאום הובלה', '5', false],
      ['הובלות היום', '2', false],
      ['פניות חדשות', '4', false],
      ['תשלומים לבדיקה', '1', true],
      ['מוצרים שאזלו', '0', false],
    ]);
  });
});

describe('DashboardPage', () => {
  let fixture: ComponentFixture<DashboardPage>;
  let respond: () => Observable<DashboardStats>;
  let requests: number;
  const el = () => fixture.nativeElement as HTMLElement;
  const values = () => [...el().querySelectorAll('.value')].map((v) => v.textContent?.trim());

  beforeEach(() => {
    vi.useFakeTimers();
    requests = 0;
    respond = () => of(STATS);
    TestBed.configureTestingModule({
      imports: [DashboardPage],
      providers: [
        provideRouter([]),
        {
          provide: AdminDashboardApiService,
          useValue: {
            get: () => {
              requests++;
              return respond();
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(DashboardPage);
    vi.advanceTimersByTime(0);
    fixture.detectChanges();
  });

  afterEach(() => vi.useRealTimers());

  it('shows the numbers and the time they were calculated, in Israel time', () => {
    expect(values()[0]).toBe('3');
    expect(el().textContent).toContain('עודכן ב-14:05');
  });

  it('asks again every minute', () => {
    vi.advanceTimersByTime(DASHBOARD_REFRESH_MS);

    expect(requests).toBe(2);
  });

  it('asks at once on "רענון"', () => {
    el().querySelector<HTMLButtonElement>('button')!.click();

    expect(requests).toBe(2);
  });

  it('keeps the last numbers with a message when a refresh fails', () => {
    respond = () => throwError(() => new Error('down'));

    vi.advanceTimersByTime(DASHBOARD_REFRESH_MS);
    fixture.detectChanges();

    expect(values()[0]).toBe('3');
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('מוצגים המספרים האחרונים');
  });

  it('stops asking while the tab is hidden, and asks at once when it comes back', () => {
    const state = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    document.dispatchEvent(new Event('visibilitychange'));
    vi.advanceTimersByTime(DASHBOARD_REFRESH_MS * 3);
    expect(requests).toBe(1);

    state.mockReturnValue('visible');
    document.dispatchEvent(new Event('visibilitychange'));
    vi.advanceTimersByTime(0);

    expect(requests).toBe(2);
    state.mockRestore();
  });
});
