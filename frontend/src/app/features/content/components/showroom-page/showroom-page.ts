import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { LayoutState } from '../../../../core/layout/layout.state';
import { mapsLink, telLink, wazeLink } from '../../../../core/layout/site-links';
import { srcsetOf } from '../../../../shared/image';
import { Icon } from '../../../../shared/components/icon/icon';

/**
 * The showroom page, /store (F23): the address, opening hours and phone from the store details, the showroom photos,
 * and buttons for Waze, Google Maps and calling. Visitors come without an appointment, so there is no booking form.
 * A detail the owner has not filled yet is simply left out.
 */
@Component({
  selector: 'app-showroom-page',
  imports: [Icon],
  templateUrl: './showroom-page.html',
  styleUrl: './showroom-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShowroomPage {
  protected readonly site = inject(LayoutState).site;
  protected readonly srcsetOf = srcsetOf;

  protected readonly address = computed(() => this.site()?.address.trim() ?? '');
  protected readonly phone = computed(() => this.site()?.phone.trim() ?? '');
  protected readonly hours = computed(() => this.site()?.openingHours.trim() ?? '');
  protected readonly images = computed(() => this.site()?.showroomImages ?? []);
  protected readonly waze = computed(() => (this.address() ? wazeLink(this.address()) : null));
  protected readonly maps = computed(() => (this.address() ? mapsLink(this.address()) : null));
  protected readonly tel = computed(() => (this.phone() ? telLink(this.phone()) : null));
  /** Nothing filled yet: the page says the details are on their way. */
  protected readonly empty = computed(
    () => !this.address() && !this.phone() && !this.hours() && !this.images().length,
  );
}
