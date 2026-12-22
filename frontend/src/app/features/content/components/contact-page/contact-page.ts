import { afterNextRender, ChangeDetectionStrategy, Component, computed, ElementRef, inject, Injector, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LayoutState } from '../../../../core/layout/layout.state';
import { SITE_LINKS, telLink, wazeLink } from '../../../../core/layout/site-links';
import { SeoService } from '../../../../core/seo/seo.service';
import { Icon } from '../../../../shared/components/icon/icon';
import { LEAD_SENT_MESSAGE, LeadForm } from '../../../leads/components/lead-form/lead-form';

/**
 * The contact page, /contact (F24, D68): the contact form (name, phone, optional email, the message and the consent
 * box) beside the store's phone to call, the address with Waze, the opening hours and a link to the showroom page. A
 * detail the owner has not filled yet is left out. After sending, a thank-you replaces the form (and its heading), with
 * a button for another message; the focus moves to the thank-you so it is read out. The form appears only in the
 * browser, once the page is live: rendered on the server it would be wiped by hydration while a visitor on a slow
 * phone was already typing.
 */
@Component({
  selector: 'app-contact-page',
  imports: [RouterLink, Icon, LeadForm],
  templateUrl: './contact-page.html',
  styleUrls: ['../showroom-page/showroom-page.scss', './contact-page.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContactPage {
  private readonly site = inject(LayoutState).site;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly links = SITE_LINKS;
  protected readonly sentMessage = LEAD_SENT_MESSAGE.contact;

  protected readonly address = computed(() => this.site()?.address.trim() ?? '');
  protected readonly phone = computed(() => this.site()?.phone.trim() ?? '');
  protected readonly hours = computed(() => this.site()?.openingHours.trim() ?? '');
  protected readonly tel = computed(() => (this.phone() ? telLink(this.phone()) : null));
  protected readonly waze = computed(() => (this.address() ? wazeLink(this.address()) : null));
  /** The form was sent: the thank-you shows in its place. */
  protected readonly sent = signal(false);
  /** The page is live in the browser: the form can show (not on the server, see above). */
  protected readonly ready = signal(false);

  /** קובע את פרטי העמוד למנועי חיפוש, ומציג את הטופס רק כשהעמוד כבר פעיל בדפדפן. */
  constructor() {
    afterNextRender(() => this.ready.set(true));
    inject(SeoService).set({
      title: 'צור קשר',
      description: 'שאלה, בקשה או הערה? השאירו פרטים ונחזור אליכם, או התקשרו ובואו לאולם התצוגה.',
      canonical: SITE_LINKS.contact,
    });
  }

  /** הפנייה נשלחה: הודעת התודה מחליפה את הטופס ומקבלת את הפוקוס. */
  protected onSent(): void {
    this.sent.set(true);
    this.focusOn('.thanks');
  }

  /** פנייה נוספת: הטופס חוזר ריק, והפוקוס עובר לשדה הראשון. */
  protected another(): void {
    this.sent.set(false);
    this.focusOn('app-lead-form input');
  }

  /** מעביר את הפוקוס לאלמנט אחרי שהתצוגה התעדכנה. */
  private focusOn(selector: string): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), {
      injector: this.injector,
    });
  }
}
