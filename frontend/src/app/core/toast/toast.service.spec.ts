import { TestBed } from '@angular/core/testing';
import { TOAST_MS, ToastService } from './toast.service';

describe('ToastService', () => {
  let toast: ToastService;

  beforeEach(() => {
    vi.useFakeTimers();
    toast = TestBed.inject(ToastService);
  });

  afterEach(() => vi.useRealTimers());

  it('shows a message and hides it after a few seconds', () => {
    toast.show('נשלח');
    expect(toast.message()).toBe('נשלח');

    vi.advanceTimersByTime(TOAST_MS);
    expect(toast.message()).toBeNull();
  });

  it('replaces the message and restarts the timer', () => {
    toast.show('ראשון');
    vi.advanceTimersByTime(TOAST_MS - 100);
    toast.show('שני');
    vi.advanceTimersByTime(200);

    expect(toast.message()).toBe('שני');
  });

  it('hides at once on dismiss', () => {
    toast.show('נשלח');
    toast.dismiss();

    expect(toast.message()).toBeNull();
  });
});
