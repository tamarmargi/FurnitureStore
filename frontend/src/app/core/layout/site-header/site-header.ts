import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Icon } from '../../../shared/components/icon/icon';
import { ShekelPipe } from '../../../shared/pipes/shekel.pipe';
import { SITE_LINKS } from '../site-links';

/**
 * The main header row (logo, search, account, cart). It stays at the top while scrolling (D46); the top bar and the
 * menu scroll away. Below the desktop breakpoint it shows the menu button and the search moves to a second line.
 * The autocomplete comes in T-22; for now the search sends the visitor to the results page.
 */
@Component({
  selector: 'app-site-header',
  imports: [RouterLink, FormsModule, Icon, ShekelPipe],
  templateUrl: './site-header.html',
  styleUrl: './site-header.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SiteHeader {
  private readonly router = inject(Router);

  readonly storeName = input.required<string>();
  /** null until the cart loads in the browser: no badge is shown. */
  readonly cartCount = input<number | null>(null);
  readonly cartTotal = input<number | null>(null);
  readonly signedIn = input(false);
  readonly menuOpen = input(false);
  readonly openMenu = output<void>();

  protected readonly links = SITE_LINKS;
  protected query = '';
  protected readonly cartLabel = computed(() => {
    const count = this.cartCount();
    return count ? `סל הקניות, ${count} פריטים` : 'סל הקניות';
  });

  /** שולח לעמוד תוצאות החיפוש עם הטקסט שהוקלד, ולא עושה כלום כשהשדה ריק. */
  protected search(): void {
    const q = this.query.trim();
    if (q) {
      this.router.navigate([SITE_LINKS.search], { queryParams: { q } });
    }
  }
}
