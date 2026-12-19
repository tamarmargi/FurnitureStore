import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';
import { CategoryNode } from '../../../models/category.model';
import { categoryLink, SITE_LINKS } from '../site-links';

/**
 * The desktop menu by room (F01). A top category with subcategories opens a mega menu: a simple list of its
 * subcategories and their children (D46), on hover, keyboard focus or click; Escape and navigation close it.
 */
@Component({
  selector: 'app-main-nav',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './main-nav.html',
  styleUrl: './main-nav.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'onEscape()' },
})
export class MainNav {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly document = inject(DOCUMENT);
  readonly menu = input<CategoryNode[]>([]);

  protected readonly links = SITE_LINKS;
  protected readonly categoryLink = categoryLink;
  /** Id of the top category whose mega menu is open. */
  protected readonly openId = signal<number | null>(null);
  /** Pointer type of the last press on a menu button ('' for the keyboard), read by onClick. */
  protected lastPointer = '';

  /** סוגר את המגה-מניו בכל מעבר עמוד. */
  constructor() {
    inject(Router)
      .events.pipe(
        filter((e) => e instanceof NavigationStart),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => this.openId.set(null));
  }

  /** פותח וסוגר ב-hover רק לעכבר. במסך מגע הלחיצה היא שפותחת וסוגרת. */
  protected onPointer(event: PointerEvent, id: number | null): void {
    if (event.pointerType === 'mouse') {
      this.openId.set(id);
    }
  }

  /** בלחיצת עכבר משאיר את התפריט פתוח (ה-hover כבר פתח אותו). במגע או במקלדת (Enter, רווח) פותח וסוגר. */
  protected onClick(event: MouseEvent, id: number): void {
    // event.detail is 0 for a click made with the keyboard (Enter / Space), whatever the last pointer was.
    const byMouse = event.detail > 0 && this.lastPointer === 'mouse';
    this.lastPointer = '';
    if (byMouse) {
      this.openId.set(id);
    } else {
      this.openId.update((current) => (current === id ? null : id));
    }
  }

  /** סוגר את המגה-מניו הפתוח. */
  protected close(): void {
    this.openId.set(null);
  }

  /** סוגר כשהפוקוס יוצא מהפריט (Tab אחרי הקישור האחרון), ולא כשהוא זז בתוכו. */
  protected onFocusOut(event: FocusEvent, item: HTMLElement): void {
    if (!item.contains(event.relatedTarget as Node | null)) {
      this.close();
    }
  }

  /** Escape סוגר את התפריט הפתוח מכל מקום, ואם הפוקוס היה בתוכו מחזיר אותו לכפתור החדר. */
  protected onEscape(): void {
    const id = this.openId();
    if (id === null) {
      return;
    }
    const trigger = this.host.nativeElement.querySelector<HTMLButtonElement>(
      `[aria-controls="mega-${id}"]`,
    );
    const focusInside = trigger?.parentElement?.contains(this.document.activeElement) ?? false;
    this.close();
    if (focusInside) {
      trigger?.focus();
    }
  }
}
