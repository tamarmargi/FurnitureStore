import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from '../../../shared/components/icon/icon';
import { ShekelPipe } from '../../../shared/pipes/shekel.pipe';
import { SearchBox } from '../../../features/search/components/search-box/search-box';
import { SITE_LINKS } from '../site-links';
import { injectLoginReturn } from '../current-url';

/**
 * The main header row (logo, search, account, cart). It stays at the top while scrolling (D46); the top bar and the
 * menu scroll away. Below the desktop breakpoint it shows the menu button and the search moves to a second line.
 * The search with suggestions is SearchBox (T-22).
 */
@Component({
  selector: 'app-site-header',
  imports: [RouterLink, Icon, ShekelPipe, SearchBox],
  templateUrl: './site-header.html',
  styleUrl: './site-header.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // The site's banner landmark, so the logo, account and cart are inside a landmark (IS 5568).
  host: { role: 'banner' },
})
export class SiteHeader {
  readonly storeName = input.required<string>();
  /** null until the cart loads in the browser: no badge is shown. */
  readonly cartCount = input<number | null>(null);
  readonly cartTotal = input<number | null>(null);
  readonly signedIn = input(false);
  /** An admin sees a link to the admin area (D58). */
  readonly isAdmin = input(false);
  readonly menuOpen = input(false);
  readonly openMenu = output<void>();
  /** The cart icon opens the side window (D52); a click with Ctrl/Cmd/Shift still follows the link. */
  readonly openCart = output<void>();

  protected readonly links = SITE_LINKS;
  /** Back to this page after signing in (D56). */
  protected readonly loginReturn = injectLoginReturn();
  protected readonly cartLabel = computed(() => {
    const count = this.cartCount();
    return count ? `סל הקניות, ${count} פריטים` : 'סל הקניות';
  });

  /**
   * לחיצה רגילה על הסל פותחת את חלון הסל בצד; לחיצה עם מקש (חלון או לשונית חדשה) ממשיכה לעמוד הסל. הקישור הוא href
   * רגיל ולא routerLink, כי routerLink מנווט גם אחרי preventDefault.
   */
  protected onCartClick(event: MouseEvent): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
    event.preventDefault();
    this.openCart.emit();
  }
}
