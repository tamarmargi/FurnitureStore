import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { srcsetOf } from '../../../../shared/image';

export interface Crumb {
  label: string;
  link: string;
}

export interface SubLink {
  label: string;
  link: string;
  active: boolean;
}

/**
 * The top of a category or sale page (D48): the category banner from the admin with the name over it (a deep-green
 * strip when there is no banner), breadcrumbs, the product count, the owner's top text, and quick links between
 * subcategories (F03).
 */
@Component({
  selector: 'app-catalog-header',
  imports: [RouterLink],
  templateUrl: './catalog-header.html',
  styleUrl: './catalog-header.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CatalogHeader {
  readonly title = input.required<string>();
  readonly bannerUrl = input<string | null>(null);
  readonly topText = input<string | null>(null);
  readonly crumbs = input<Crumb[]>([]);
  /** null while the first page loads. */
  readonly total = input<number | null>(null);
  readonly subLinks = input<SubLink[]>([]);

  protected readonly srcsetOf = srcsetOf;
}
