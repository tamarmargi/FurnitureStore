import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ToastService } from './toast.service';

/** The short message at the bottom of the screen (ToastService). The live region is always there, so it is read. */
@Component({
  selector: 'app-toast',
  template: `
    <div class="region" role="status" aria-live="polite">
      @if (toast.message(); as text) {
        <div class="toast">
          <span>{{ text }}</span>
          <button type="button" aria-label="סגירת ההודעה" (click)="toast.dismiss()">✕</button>
        </div>
      }
    </div>
  `,
  styleUrl: './toast.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Toast {
  protected readonly toast = inject(ToastService);
}
