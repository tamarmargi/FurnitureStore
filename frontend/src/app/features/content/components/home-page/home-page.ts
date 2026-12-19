import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';

/** Temporary home page; the real one (banners, rooms, deals, showroom) is built in T-26. */
@Component({
  selector: 'app-home-page',
  imports: [RouterLink],
  templateUrl: './home-page.html',
  styleUrl: './home-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HomePage {
  protected readonly links = SITE_LINKS;
}
