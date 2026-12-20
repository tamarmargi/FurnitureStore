import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CartLine as CartLineModel } from '../../../../models/cart.model';
import { srcsetOf } from '../../../../shared/image';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { MAX_LINE_QUANTITY } from '../../cart.state';

/**
 * One cart line (F15): image, name, the choices and add-ons, a problem the server found (sold out, quantity not
 * available) and the line total. On the cart page the quantity can be changed; in the side window (compact) it is
 * only shown. Display only: changes are emitted to the cart state.
 */
@Component({
  selector: 'app-cart-line',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './cart-line.html',
  styleUrl: './cart-line.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CartLine {
  readonly line = input.required<CartLineModel>();
  /** The quantity shown (the one chosen, before the server confirms it). */
  readonly quantity = input.required<number>();
  readonly compact = input(false);

  readonly quantityChanged = output<number>();
  readonly removed = output<void>();

  protected readonly max = MAX_LINE_QUANTITY;
  protected readonly imageFailed = signal(false);
  protected readonly srcset = computed(() => srcsetOf(this.line().imageUrl));
  protected readonly productLink = computed(() => ['/product', this.line().slug]);
  /** The id of the problem text, which the quantity field points to (the side window has its own copy). */
  protected readonly issueId = computed(
    () => `cart-line-issue-${this.compact() ? 'drawer-' : ''}${this.line().id}`,
  );
  /** "צבע: אפור · ידיות: זהב · + פינוי רהיט ישן". */
  protected readonly details = computed(() =>
    [
      ...this.line().choices.map((c) => `${c.name}: ${c.value}`),
      ...this.line().addons.map((a) => `+ ${a.name}`),
    ].join(' · '),
  );

  /** שולח כמות שהוקלדה, ומחזיר לשדה את הכמות החוקית (1 עד 99). */
  protected typeQuantity(input: HTMLInputElement): void {
    const quantity = Math.min(Math.max(Math.round(Number(input.value)) || 1, 1), MAX_LINE_QUANTITY);
    this.quantityChanged.emit(quantity);
    input.value = String(quantity);
  }
}
