import { ChangeDetectionStrategy, Component, ElementRef, inject, Injector, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AdminBanner } from '../../../../../models/admin-content.model';
import { formatDate, todayInIsrael } from '../../../orders/order-labels';
import { BannersListState } from '../../banners-list.state';
import { focusMoved } from '../../../admin-forms';

/** מצב הבאנר במילים: מוצג עכשיו, כבוי, עוד לא התחיל או הסתיים (לפי התאריך של היום בישראל). */
export function bannerState(b: AdminBanner, today = todayInIsrael()): { label: string; live: boolean } {
  if (b.isLive) return { label: 'מוצג עכשיו', live: true };
  if (!b.isActive) return { label: 'כבוי', live: false };
  if (b.startsOn && b.startsOn > today) return { label: `יתחיל ב-${formatDate(b.startsOn)}`, live: false };
  if (b.endsOn && b.endsOn < today) return { label: 'הסתיים', live: false };
  return { label: 'לא מוצג', live: false };
}

/** טווח התאריכים במילים ("תמיד" כשאין הגבלה). */
export function bannerDates(b: AdminBanner): string {
  if (!b.startsOn && !b.endsOn) return 'תמיד';
  if (!b.endsOn) return `מ-${formatDate(b.startsOn!)}`;
  if (!b.startsOn) return `עד ${formatDate(b.endsOn)}`;
  return `${formatDate(b.startsOn)} – ${formatDate(b.endsOn)}`;
}

/**
 * The home-page banners, /admin/content/banners (T-46 client, F28, D35, D64): each banner with its picture, dates and
 * whether it shows now, in display order — moved with arrows or by dragging the grip, saved at once. A banner opens in
 * a side panel over the list (/admin/content/banners/{id}, or "new").
 */
@Component({
  selector: 'app-banners-tab',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './banners-tab.html',
  styleUrls: ['../../content-forms.scss', './banners-tab.scss'],
  providers: [BannersListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // Pressing the grip and letting go anywhere without dragging disarms the row.
  host: { '(document:pointerup)': 'dragArmed.set(null)' },
})
export class BannersTab {
  protected readonly list = inject(BannersListState);
  protected readonly bannerState = bannerState;
  protected readonly bannerDates = bannerDates;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  /** The banner whose grip was pressed: only that row can be dragged. */
  protected readonly dragArmed = signal<number | null>(null);
  protected readonly dragging = signal<number | null>(null);
  protected readonly over = signal<number | null>(null);

  /** מזיז באנר מקום אחד בחצים ושומר; הפוקוס עובר איתו (לקישור שלו, כי החצים נעולים בזמן השמירה). */
  protected moveBy(index: number, by: -1 | 1): void {
    this.list.move(index, index + by);
    focusMoved(this.host.nativeElement, this.injector, index + by, by);
  }

  /** מתחיל גרירה של באנר (רק מהידית). */
  protected onDragStart(index: number, event: DragEvent): void {
    if (this.dragArmed() !== index || this.list.reordering()) {
      event.preventDefault();
      return;
    }
    this.dragging.set(index);
    event.dataTransfer?.setData('text/plain', String(index));
  }

  /** מאפשר שחרור מעל באנר אחר. */
  protected onDragOver(index: number, event: DragEvent): void {
    if (this.dragging() === null) return;
    event.preventDefault();
    this.over.set(index);
  }

  /** משחרר את הבאנר במקום החדש ושומר את הסדר. */
  protected onDrop(index: number, event: DragEvent): void {
    event.preventDefault();
    const from = this.dragging();
    this.onDragEnd();
    if (from !== null) this.list.move(from, index);
  }

  /** מסיים גרירה. */
  protected onDragEnd(): void {
    this.dragging.set(null);
    this.over.set(null);
    this.dragArmed.set(null);
  }
}
