import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { typeLabel } from '../../../categories/components/category-attributes-tab/category-attributes-tab';
import { AttributesListState } from '../../attributes-list.state';

/**
 * The attribute library, /admin/attributes (T-49 client, F27, D37, D63): every attribute with its type, number of
 * values, categories and products, and whether it is hidden. An attribute opens in a side panel over the list
 * (/admin/attributes/{id}, or "new"), so the list stays as it was.
 */
@Component({
  selector: 'app-attributes-page',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './attributes-page.html',
  styleUrl: './attributes-page.scss',
  providers: [AttributesListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AttributesPage {
  protected readonly list = inject(AttributesListState);
  protected readonly typeLabel = typeLabel;
}
