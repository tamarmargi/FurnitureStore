import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FilterChip } from '../../catalog-list.state';

/** The active filters as removable chips, with "נקה הכול" (F03). */
@Component({
  selector: 'app-active-filters',
  template: `
    @if (chips().length) {
      <ul class="chips" aria-label="מסננים פעילים">
        @for (chip of chips(); track chip.id) {
          <li>
            <button
              type="button"
              class="chip"
              (click)="chip.remove()"
              [attr.aria-label]="'הסרת הסינון ' + chip.label"
            >
              {{ chip.label }} <span aria-hidden="true">✕</span>
            </button>
          </li>
        }
        <li><button type="button" class="clear" (click)="clearAll.emit()">נקה הכול</button></li>
      </ul>
    }
  `,
  styles: `
    .chips {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
      align-items: center;
    }
    .chip {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      border: 1px solid var(--g1);
      background: var(--g0);
      border-radius: 99px;
      padding: 5px 14px;
      font-size: 13px;
      color: var(--g8);
    }
    .clear {
      font-size: 13.5px;
      font-weight: 700;
      color: var(--g7);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ActiveFilters {
  readonly chips = input<FilterChip[]>([]);
  readonly clearAll = output<void>();
}
