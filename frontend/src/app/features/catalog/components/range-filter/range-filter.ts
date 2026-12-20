import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  linkedSignal,
  output,
} from '@angular/core';

export interface RangeValue {
  min: number | null;
  max: number | null;
}

/**
 * A range filter (price, or a number attribute such as firmness): a two-handle slider plus "מ-" / "עד" fields for an
 * exact value. Every change is emitted at once; the list state waits 300 ms before applying it. An end left at its
 * bound is sent as null (no limit on that side).
 */
@Component({
  selector: 'app-range-filter',
  templateUrl: './range-filter.html',
  styleUrl: './range-filter.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RangeFilter {
  /** Accessible name, e.g. "מחיר". */
  readonly label = input.required<string>();
  readonly boundMin = input.required<number>();
  readonly boundMax = input.required<number>();
  readonly valueMin = input<number | null>(null);
  readonly valueMax = input<number | null>(null);
  readonly step = input(1);
  /** Shown after the numbers ("₪", "ס"מ"). */
  readonly unit = input('');
  readonly changed = output<RangeValue>();

  protected readonly low = linkedSignal(() => this.clamp(this.valueMin() ?? this.boundMin()));
  protected readonly high = linkedSignal(() => this.clamp(this.valueMax() ?? this.boundMax()));
  /** Position of the selected part on the track, in percent from the start (the right side in Hebrew). */
  protected readonly fill = computed(() => {
    const span = this.boundMax() - this.boundMin() || 1;
    return {
      start: ((this.low() - this.boundMin()) / span) * 100,
      end: ((this.boundMax() - this.high()) / span) * 100,
    };
  });

  /** Brings the low handle above the high one when both sit at the top end, so it can still be dragged down. */
  protected readonly lowOnTop = computed(() => this.low() >= this.boundMax() - this.step());

  /**
   * מעדכן את הקצה הנמוך מהסליידר או מהשדה: שדה ריק מבטל את הגבול, וערך מחוץ לטווח או מעל הקצה הגבוה מתוקן,
   * גם בתוך השדה עצמו.
   */
  protected setLow(input: HTMLInputElement): void {
    const value = input.value === '' ? this.boundMin() : Number(input.value);
    if (Number.isFinite(value)) {
      this.low.set(Math.min(this.clamp(value), this.high()));
      this.emit();
    }
    input.value = String(this.low());
  }

  /**
   * מעדכן את הקצה הגבוה מהסליידר או מהשדה: שדה ריק מבטל את הגבול, וערך מחוץ לטווח או מתחת לקצה הנמוך מתוקן,
   * גם בתוך השדה עצמו.
   */
  protected setHigh(input: HTMLInputElement): void {
    const value = input.value === '' ? this.boundMax() : Number(input.value);
    if (Number.isFinite(value)) {
      this.high.set(Math.max(this.clamp(value), this.low()));
      this.emit();
    }
    input.value = String(this.high());
  }

  /** שולח את הטווח, כשקצה שנמצא על הגבול נשלח כ-null (בלי הגבלה מהצד הזה). */
  private emit(): void {
    this.changed.emit({
      min: this.low() <= this.boundMin() ? null : this.low(),
      max: this.high() >= this.boundMax() ? null : this.high(),
    });
  }

  /** מגביל ערך לגבולות הטווח. */
  private clamp(value: number): number {
    return Math.min(Math.max(value, this.boundMin()), this.boundMax());
  }
}
