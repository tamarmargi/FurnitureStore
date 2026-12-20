import {
  ChangeDetectionStrategy,
  Component,
  effect,
  ElementRef,
  inject,
  PLATFORM_ID,
  viewChild,
} from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { CartState } from '../../cart.state';
import { CartLine } from '../cart-line/cart-line';
import { CartSummary } from '../cart-summary/cart-summary';

/**
 * The cart side window (F14, D52): opened from the header cart icon, or by "הוספה לסל" (then its heading says
 * "נוסף לסל"). Shows the lines, the totals and "להמשך הזמנה" / "לסל הקניות". A native modal <dialog> gives the
 * focus trap and Escape; clicking the dimmed backdrop or any link inside closes it, and so does any page change
 * (CartState closes it on NavigationStart, also for Back).
 */
@Component({
  selector: 'app-mini-cart',
  imports: [RouterLink, CartLine, CartSummary],
  templateUrl: './mini-cart.html',
  styleUrl: './mini-cart.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MiniCart {
  protected readonly cart = inject(CartState);
  protected readonly links = SITE_LINKS;
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  /** פותח וסוגר את ה-dialog לפי מצב הסל (בדפדפן בלבד). */
  constructor() {
    const isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
    effect(() => {
      const dialog = this.dialog().nativeElement;
      if (!isBrowser) return;
      if (this.cart.drawerOpen() && !dialog.open) dialog.showModal();
      else if (!this.cart.drawerOpen() && dialog.open) dialog.close();
    });
  }

  /** לחיצה על הרקע (ה-dialog עצמו ולא התוכן שלו) סוגרת את החלון. */
  protected onDialogClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.cart.closeDrawer();
  }

  /**
   * לחיצה על קישור בתוך החלון סוגרת אותו (גם כשהקישור לעמוד שכבר פתוח, כמו /cart), אבל לא קישור חסום ולא לחיצה
   * עם מקש שפותחת לשונית חדשה.
   */
  protected onPanelClick(event: MouseEvent): void {
    const link = (event.target as Element | null)?.closest('a');
    if (!link || link.getAttribute('aria-disabled') === 'true') return;
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    this.cart.closeDrawer();
  }
}
