import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/** "טען עוד מוצרים · 16 מתוך 64" (F03), with a waiting state and a retry message if loading failed. */
@Component({
  selector: 'app-load-more',
  template: `
    <p class="shown">מוצגים {{ shown() }} מתוך {{ total() }} מוצרים</p>
    @if (error()) {
      <p class="error" role="alert">לא הצלחנו לטעון עוד מוצרים.</p>
    }
    @if (hasMore()) {
      <button type="button" class="btn btn-outline" [disabled]="loading()" (click)="more.emit()">
        {{ loading() ? 'טוען…' : error() ? 'נסו שוב' : 'טען עוד מוצרים' }}
      </button>
    }
  `,
  styles: `
    :host {
      display: grid;
      justify-items: center;
      gap: 10px;
      padding-top: 8px;
    }
    .shown,
    .error {
      margin: 0;
      font-size: 13.5px;
      color: var(--mut);
    }
    .error {
      color: var(--danger);
    }
    button:disabled {
      opacity: 0.6;
      cursor: progress;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoadMore {
  readonly shown = input.required<number>();
  readonly total = input.required<number>();
  readonly hasMore = input(false);
  readonly loading = input(false);
  readonly error = input(false);
  readonly more = output<void>();
}
