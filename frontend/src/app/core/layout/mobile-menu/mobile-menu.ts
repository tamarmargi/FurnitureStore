import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  output,
  PLATFORM_ID,
  signal,
  viewChild,
} from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { CategoryNode } from '../../../models/category.model';
import { Icon } from '../../../shared/components/icon/icon';
import { injectLoginReturn } from '../current-url';
import { categoryLink, SITE_LINKS } from '../site-links';

/**
 * The menu drawer below the desktop breakpoint (F01): rooms as an accordion. A native modal <dialog> gives the
 * focus trap, Escape and an inert page behind it; clicking the dimmed backdrop or navigating closes it.
 */
@Component({
  selector: 'app-mobile-menu',
  imports: [RouterLink, Icon],
  templateUrl: './mobile-menu.html',
  styleUrl: './mobile-menu.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MobileMenu {
  readonly open = input(false);
  readonly menu = input<CategoryNode[]>([]);
  readonly signedIn = input(false);
  readonly isAdmin = input(false);
  readonly closed = output<void>();

  protected readonly links = SITE_LINKS;
  /** Back to this page after signing in (D56). */
  protected readonly loginReturn = injectLoginReturn();
  protected readonly categoryLink = categoryLink;
  protected readonly expandedId = signal<number | null>(null);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  /** פותח וסוגר את ה-dialog לפי open (בדפדפן בלבד), וסוגר את התפריט בכל מעבר עמוד. */
  constructor() {
    const isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
    effect(() => {
      const dialog = this.dialog().nativeElement;
      if (!isBrowser) {
        return;
      }
      if (this.open() && !dialog.open) {
        dialog.showModal();
      } else if (!this.open() && dialog.open) {
        dialog.close();
      }
    });

    inject(Router)
      .events.pipe(
        filter((e) => e instanceof NavigationStart),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => this.requestClose());
  }

  /** פותח או סוגר את רשימת תתי-הקטגוריות של חדר באקורדיון. */
  protected toggle(id: number): void {
    this.expandedId.update((current) => (current === id ? null : id));
  }

  /** לחיצה על ה-dialog עצמו ולא על התוכן שלו היא לחיצה על הרקע, והיא סוגרת את התפריט. */
  protected onDialogClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) {
      this.requestClose();
    }
  }

  /** מבקש מההורה לסגור את התפריט (כפתור הסגירה, Escape, רקע או ניווט), רק אם הוא פתוח. */
  protected requestClose(): void {
    if (this.open()) {
      this.closed.emit();
    }
  }
}
