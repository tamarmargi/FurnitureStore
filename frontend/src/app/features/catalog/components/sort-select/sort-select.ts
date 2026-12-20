import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { SORT_OPTIONS, SortKey } from '../../../../models/product-query.model';

/**
 * The sort menu (F03): recommended, best selling, price up/down, newest, and on search "best match" (T-22).
 * A native select works with every input.
 */
@Component({
  selector: 'app-sort-select',
  template: `
    <label class="sort">
      <span>מיון:</span>
      <select [value]="value()" (change)="changed.emit($any($event.target).value)">
        @for (option of options(); track option.key) {
          <option [value]="option.key" [selected]="option.key === value()">
            {{ option.label }}
          </option>
        }
      </select>
    </label>
  `,
  styles: `
    .sort {
      display: inline-flex;
      align-items: center;
      gap: 8px;
      font-size: 14px;
      color: var(--mut);
    }
    select {
      font: inherit;
      color: var(--ink);
      font-weight: 700;
      border: 1px solid var(--line);
      border-radius: var(--radius-sm);
      padding: 8px 12px;
      background: var(--white);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SortSelect {
  readonly value = input.required<SortKey>();
  /** "הכי מתאים" is offered only on the search results. */
  readonly searchMode = input(false);
  readonly changed = output<SortKey>();

  protected readonly options = computed(() =>
    SORT_OPTIONS.filter((o) => o.key !== 'relevance' || this.searchMode()),
  );
}
