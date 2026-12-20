import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from '../../../shared/components/icon/icon';
import { ShekelPipe } from '../../../shared/pipes/shekel.pipe';
import { SearchBox } from '../../../features/search/components/search-box/search-box';
import { SITE_LINKS } from '../site-links';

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
})
export class SiteHeader {
  readonly storeName = input.required<string>();
  /** null until the cart loads in the browser: no badge is shown. */
  readonly cartCount = input<number | null>(null);
  readonly cartTotal = input<number | null>(null);
  readonly signedIn = input(false);
  readonly menuOpen = input(false);
  readonly openMenu = output<void>();

  protected readonly links = SITE_LINKS;
  protected readonly cartLabel = computed(() => {
    const count = this.cartCount();
    return count ? `סל הקניות, ${count} פריטים` : 'סל הקניות';
  });
}
