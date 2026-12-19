import { computed, Injectable, signal } from '@angular/core';

/** Counts API calls in flight, for the loading bar at the top of the page. */
@Injectable({ providedIn: 'root' })
export class LoadingService {
  private readonly pending = signal(0);
  readonly isLoading = computed(() => this.pending() > 0);

  /** מסמן שקריאה נוספת התחילה. */
  start(): void {
    this.pending.update((n) => n + 1);
  }

  /** מסמן שקריאה הסתיימה, בלי לרדת מתחת לאפס. */
  stop(): void {
    this.pending.update((n) => Math.max(0, n - 1));
  }
}
