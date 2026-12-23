import { DOCUMENT } from '@angular/common';
import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  viewChild,
} from '@angular/core';
import { ConfirmService } from './confirm.service';

/**
 * The confirm window (D71): a modal <dialog> with the question, "ביטול" and the confirm button, drawn over everything
 * (also over a side panel, which is itself a modal dialog). The focus starts on "ביטול", so Enter never confirms a
 * deletion by mistake; Escape or closing answers "no", and the focus returns to where it was.
 */
@Component({
  selector: 'app-confirm-host',
  templateUrl: './confirm-host.html',
  styleUrl: './confirm-host.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmHost {
  protected readonly confirm = inject(ConfirmService);
  private readonly document = inject(DOCUMENT);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private opener: HTMLElement | null = null;

  /** נרשם כחלון השאלות של הדף, ופותח או סוגר את החלון לפי השאלה שממתינה. */
  constructor() {
    this.confirm.hostReady = true;
    inject(DestroyRef).onDestroy(() => {
      this.confirm.hostReady = false;
      this.confirm.answer(false);
    });
    afterRenderEffect(() => {
      const request = this.confirm.pending();
      const dialog = this.dialog()?.nativeElement;
      if (!dialog) return;
      if (request && !dialog.open) {
        this.opener = this.document.activeElement as HTMLElement | null;
        dialog.showModal();
        dialog.querySelector<HTMLButtonElement>('.cancel')?.focus();
      } else if (!request && dialog.open) {
        dialog.close();
        if (this.opener?.isConnected) this.opener.focus();
        this.opener = null;
      }
    });
  }

  /** החלון נסגר בלי cancel (הדפדפן לא אפשר לבטל את Escape): תשובה "לא", אלא אם כבר נפתח שוב לשאלה חדשה. */
  protected onClosed(): void {
    if (!this.dialog()?.nativeElement.open) this.confirm.answer(false);
  }

  /** Escape: תשובה "לא" (החלון נסגר דרך התשובה). */
  protected onCancel(event: Event): void {
    event.preventDefault();
    this.confirm.answer(false);
  }
}
