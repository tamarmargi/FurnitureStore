import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AdminImagesApiService, ImageFolder } from '../../../../../services/admin-images-api.service';
import { errorMessage } from '../../../admin-forms';

/** The largest image the server accepts (D40). */
export const MAX_IMAGE_BYTES = 20 * 1024 * 1024;

/**
 * One image chosen by upload or by link (T-46 client, D35, D40), with a small preview. Tells the form while an upload
 * runs (so it can hold the save) and when one fails.
 */
@Component({
  selector: 'app-image-field',
  templateUrl: './image-field.html',
  styleUrls: ['../../content-forms.scss', './image-field.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageField {
  private readonly images = inject(AdminImagesApiService);
  private readonly destroyRef = inject(DestroyRef);
  readonly label = input.required<string>();
  readonly value = input<string>('');
  readonly folder = input.required<ImageFolder>();
  readonly hint = input<string>('');
  readonly valueChange = output<string>();
  readonly busyChange = output<boolean>();
  readonly failed = output<string>();
  protected readonly uploading = signal(false);

  /** מעלה את הקובץ שנבחר ומכניס את הכתובת שלו לשדה. */
  protected upload(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > MAX_IMAGE_BYTES) {
      this.failed.emit(`הקובץ ${file.name} גדול מ-20MB.`);
      return;
    }
    this.setBusy(true);
    // Closing the form stops the upload: nothing is left to tell.
    this.images.upload([file], this.folder()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: ([image]) => {
        this.setBusy(false);
        if (image) this.valueChange.emit(image.url);
      },
      error: (e: unknown) => {
        this.setBusy(false);
        this.failed.emit(errorMessage(e, 'ההעלאה נכשלה.'));
      },
    });
  }

  /** מסמן שהעלאה רצה (או הסתיימה) ומודיע לטופס. */
  private setBusy(busy: boolean): void {
    this.uploading.set(busy);
    this.busyChange.emit(busy);
  }
}
