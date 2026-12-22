import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

/** A part of the content screen, with its own address. */
export const CONTENT_SECTIONS = [
  { label: 'פרטי החנות', link: 'store' },
  { label: 'פס עליון', link: 'top-bar' },
  { label: 'באנרים', link: 'banners' },
  { label: 'עמודי תוכן', link: 'pages' },
] as const;

/**
 * The content screen, /admin/content (T-46 client, F28, D35, D64): one sidebar item with four parts — store details,
 * the top bar, banners and the content pages. Each part has its own address (so Back, a refresh and a shared link
 * land on the same part, and leaving a part with unsaved changes asks first), so the parts are links styled as tabs.
 */
@Component({
  selector: 'app-content-page',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './content-page.html',
  styleUrl: './content-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContentPage {
  protected readonly sections = CONTENT_SECTIONS;
}
