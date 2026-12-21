import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ApiError } from '../../../../../../core/api-error';
import { ProductImageData } from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { ProductEditState, textOf } from '../../product-edit.state';

/** The most images a product may have (the server's limit). */
export const MAX_IMAGES = 30;

/** The server takes up to 10 files of up to 20 MB in one upload (D40). */
export const MAX_FILES_PER_UPLOAD = 10;
export const MAX_FILE_BYTES = 20 * 1024 * 1024;

/** מעביר פריט ברשימה ממקום למקום, ומחזיר רשימה חדשה. */
export function moveItem<T>(items: readonly T[], from: number, to: number): T[] {
  const next = [...items];
  if (from < 0 || from >= next.length || to < 0 || to >= next.length || from === to) return next;
  const [item] = next.splice(from, 1);
  next.splice(to, 0, item);
  return next;
}

/**
 * "תמונות" (T-42 client, F06, D40, D61): upload JPEG, PNG or WebP files (the server resizes them) or add a link; each
 * image has an alternative text, can be the main one, and can belong to a colour (so choosing the colour on the site
 * shows it). The order is changed with the arrow buttons (also from the keyboard) or by dragging with the mouse.
 * The first image is the main one unless another is marked. The video link lives here too.
 */
@Component({
  selector: 'app-product-images-tab',
  templateUrl: './images-tab.html',
  styleUrls: ['../product-tabs.scss', './images-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImagesTab {
  protected readonly state = inject(ProductEditState);
  private readonly api = inject(AdminProductEditApiService);
  protected readonly textOf = textOf;
  protected readonly maxImages = MAX_IMAGES;

  protected readonly uploading = signal(false);
  protected readonly uploadError = signal<string | null>(null);
  protected readonly link = signal('');
  /** The image being dragged, and the place it is over. */
  protected readonly dragging = signal<number | null>(null);
  protected readonly over = signal<number | null>(null);

  /**
   * The colours an image can belong to: only values the product's variants or price options use (the server takes
   * no other), named by their attribute.
   */
  protected readonly colourOptions = computed(() => {
    const d = this.state.draft();
    const used = new Set([...d.variants.flatMap((v) => v.options.map((o) => o.optionId)), ...d.priceOptions.map((p) => p.optionId)]);
    return [...this.state.variantAttributes(), ...this.state.priceOptionAttributes()].flatMap((a) =>
      a.options.filter((o) => used.has(o.id)).map((o) => ({ id: o.id, label: `${a.name}: ${o.label}` })),
    );
  });

  /** מעלה את הקבצים שנבחרו ומוסיף אותם לסוף הגלריה. */
  protected upload(input: HTMLInputElement): void {
    const files = [...(input.files ?? [])];
    input.value = '';
    if (!files.length) return;
    const room = MAX_IMAGES - this.state.draft().images.length;
    if (files.length > room) {
      this.uploadError.set(`אפשר עד ${MAX_IMAGES} תמונות למוצר (נשאר מקום ל-${Math.max(room, 0)}).`);
      return;
    }
    if (files.length > MAX_FILES_PER_UPLOAD) {
      this.uploadError.set(`אפשר להעלות עד ${MAX_FILES_PER_UPLOAD} תמונות בכל פעם.`);
      return;
    }
    const big = files.find((f) => f.size > MAX_FILE_BYTES);
    if (big) {
      this.uploadError.set(`הקובץ ${big.name} גדול מ-20MB.`);
      return;
    }
    this.uploading.set(true);
    this.uploadError.set(null);
    this.api.uploadImages(files).subscribe({
      next: (uploaded) => {
        this.uploading.set(false);
        this.addImages(uploaded.map((u) => u.url));
      },
      error: (error: unknown) => {
        this.uploading.set(false);
        // The reason per file is in errors ("files[2]": "…"); the title alone is a general "the input is not valid".
        this.uploadError.set(
          error instanceof ApiError
            ? (Object.values(error.errors).flat()[0] ?? error.title)
            : 'ההעלאה נכשלה. נסו שוב.',
        );
      },
    });
  }

  /** מוסיף תמונה מקישור (https או נתיב באתר). */
  protected addLink(): void {
    const url = this.link().trim();
    if (!url) return;
    if (this.state.draft().images.length >= MAX_IMAGES) {
      this.uploadError.set(`אפשר עד ${MAX_IMAGES} תמונות למוצר.`);
      return;
    }
    if (!/^https:\/\/|^\//.test(url)) {
      this.uploadError.set('הקישור חייב להתחיל ב-https:// או ב-/ (נתיב באתר).');
      return;
    }
    this.addImages([url]);
    this.link.set('');
  }

  /** משנה תמונה. */
  protected setImage(index: number, changes: Partial<ProductImageData>): void {
    const images = [...this.state.draft().images];
    images[index] = { ...images[index], ...changes };
    this.state.patch({ images });
  }

  /** מסמן תמונה כראשית (רק אחת). */
  protected makeMain(index: number): void {
    this.state.patch({ images: this.state.draft().images.map((img, i) => ({ ...img, isMain: i === index })) });
  }

  /** מסיר תמונה מהגלריה (הקובץ עצמו נשאר בשרת). */
  protected remove(index: number): void {
    this.state.patch({ images: this.state.draft().images.filter((_, i) => i !== index) });
  }

  /** מזיז תמונה מקום אחד קדימה או אחורה. */
  protected move(index: number, by: -1 | 1): void {
    this.state.patch({ images: moveItem(this.state.draft().images, index, index + by) });
  }

  /** מתחיל גרירה של תמונה. */
  protected onDragStart(index: number, event: DragEvent): void {
    this.dragging.set(index);
    event.dataTransfer?.setData('text/plain', String(index));
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
  }

  /** מסמן את המקום שמעליו גוררים (ומאפשר שחרור שם). */
  protected onDragOver(index: number, event: DragEvent): void {
    if (this.dragging() === null) return;
    event.preventDefault();
    this.over.set(index);
  }

  /** משחרר את התמונה הנגררת במקום החדש. */
  protected onDrop(index: number, event: DragEvent): void {
    event.preventDefault();
    const from = this.dragging();
    if (from !== null) this.state.patch({ images: moveItem(this.state.draft().images, from, index) });
    this.onDragEnd();
  }

  /** מסיים גרירה (גם בלי שחרור). */
  protected onDragEnd(): void {
    this.dragging.set(null);
    this.over.set(null);
  }

  /** מוסיף תמונות לסוף; הראשונה במוצר בלי תמונות הופכת לראשית. */
  private addImages(urls: string[]): void {
    const images = this.state.draft().images;
    const hasMain = images.some((i) => i.isMain);
    const added = urls.map((url, i) => ({ url, alt: null, isMain: !hasMain && !images.length && i === 0, optionId: null }));
    this.state.patch({ images: [...images, ...added] });
  }
}
