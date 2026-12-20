import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { ProductImage } from '../../../../models/product-details.model';
import { srcsetOf } from '../../../../shared/image';

/** Pixels a finger has to move sideways to count as a swipe. */
const SWIPE_PX = 40;

/**
 * The product gallery (F06, D51): main image with thumbnails; on a computer the image magnifies under the mouse,
 * and a click (or Enter) opens a full-screen view with arrows, keyboard and swipe; on a phone the main image is
 * swiped. Choosing a colour shows that colour's photo first.
 */
@Component({
  selector: 'app-gallery',
  templateUrl: './gallery.html',
  styleUrl: './gallery.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Gallery {
  readonly images = input.required<ProductImage[]>();
  readonly name = input.required<string>();
  /** The colour chosen; its first photo becomes the main image. */
  readonly optionId = input<number | null>(null);

  protected readonly index = signal(0);
  protected readonly zoom = signal<{ x: number; y: number } | null>(null);
  protected readonly failed = signal<ReadonlySet<string>>(new Set());
  protected readonly current = computed(() => this.images()[this.index()] ?? null);
  protected readonly srcsetOf = srcsetOf;
  private readonly lightbox = viewChild<ElementRef<HTMLDialogElement>>('lightbox');
  private swipeStart: number | null = null;
  private swiped = false;

  /** כשנבחר צבע, עובר לתמונה הראשונה של הצבע הזה (אם יש). */
  constructor() {
    effect(() => {
      const optionId = this.optionId();
      const i =
        optionId === null ? -1 : this.images().findIndex((img) => img.optionId === optionId);
      if (i >= 0) this.index.set(i);
    });
  }

  /** עובר לתמונה לפי מספרה, במעגל. */
  protected show(i: number): void {
    const count = this.images().length;
    if (count) this.index.set((i + count) % count);
  }

  /** זכוכית מגדלת בעכבר בלבד: מגדיל את התמונה סביב מקום העכבר. */
  protected onPointerMove(event: PointerEvent): void {
    if (event.pointerType !== 'mouse') return;
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    this.zoom.set({
      x: ((event.clientX - box.left) / box.width) * 100,
      y: ((event.clientY - box.top) / box.height) * 100,
    });
  }

  /** זוכר איפה התחילה נגיעה (לא עכבר), לזיהוי החלקה. */
  protected onPointerDown(event: PointerEvent): void {
    this.swipeStart = event.pointerType === 'mouse' ? null : event.clientX;
  }

  /**
   * החלקה ימינה או שמאלה עוברת לתמונה הבאה או הקודמת (בעברית ימינה = הקודמת). אחרי החלקה, הלחיצה שהדפדפן עשוי
   * לשלוח מיד אחריה לא פותחת את המסך המלא.
   */
  protected onPointerUp(event: PointerEvent): void {
    if (this.swipeStart === null) return;
    const dx = event.clientX - this.swipeStart;
    this.swipeStart = null;
    if (Math.abs(dx) < SWIPE_PX) return;
    this.swiped = true;
    this.show(this.index() + (dx > 0 ? 1 : -1));
  }

  /** נגיעה שהדפדפן ביטל (למשל גלילה של העמוד) אינה החלקה. */
  protected cancelSwipe(): void {
    this.swipeStart = null;
  }

  /** פותח את התמונה במסך מלא, אלא אם הלחיצה באה מיד אחרי החלקה. */
  protected open(): void {
    if (this.swiped) {
      this.swiped = false;
      return;
    }
    this.zoom.set(null);
    this.lightbox()?.nativeElement.showModal();
  }

  /** החלקה בתוך המסך המלא לא צריכה לחסום את הפתיחה הבאה של התמונה הראשית. */
  protected onLightboxClosed(): void {
    this.swiped = false;
  }

  /** סוגר את המסך המלא. */
  protected close(): void {
    this.lightbox()?.nativeElement.close();
  }

  /** חצים במסך המלא: ימינה = הקודמת, שמאלה = הבאה (סדר קריאה מימין לשמאל). */
  protected onLightboxKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowLeft') this.show(this.index() + 1);
    if (event.key === 'ArrowRight') this.show(this.index() - 1);
  }

  /** לחיצה על הרקע (ה-dialog עצמו) סוגרת את המסך המלא. */
  protected onLightboxClick(event: MouseEvent): void {
    if (event.target === this.lightbox()?.nativeElement) this.close();
  }

  /** מסמן תמונה שלא נטענה, כדי להציג במקומה רקע ריק. */
  protected markFailed(url: string): void {
    this.failed.update((set) => new Set(set).add(url));
  }
}
