import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { ProductDetails } from '../../../../models/product-details.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

/** One section of product information. */
interface Section {
  id: string;
  title: string;
}

/**
 * The information tabs (F09): description, specifications and dimensions, materials and care, delivery times,
 * delivery and assembly, warranty — only the sections the product has data for. Tabs on a computer (ARIA tabs with
 * arrow keys), an accordion on a phone; both show the same content.
 */
@Component({
  selector: 'app-product-tabs',
  imports: [NgTemplateOutlet, ShekelPipe],
  templateUrl: './product-tabs.html',
  styleUrl: './product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductTabs {
  readonly product = input.required<ProductDetails>();
  /** Delivery time of the chosen variant (or the product's). */
  readonly leadTime = input<{ min: number | null; max: number | null } | null>(null);

  protected readonly active = signal('description');

  protected readonly sections = computed<Section[]>(() => {
    const p = this.product();
    const all: (Section | null)[] = [
      p.description || p.shortLine ? { id: 'description', title: 'תיאור' } : null,
      { id: 'specs', title: 'מפרט ומידות' },
      p.careInstructions ? { id: 'care', title: 'חומרים וטיפול' } : null,
      this.leadTime() ? { id: 'lead', title: 'זמני אספקה' } : null,
      { id: 'delivery', title: 'הובלה והרכבה' },
      p.warrantyYears ? { id: 'warranty', title: 'אחריות' } : null,
    ];
    return all.filter((s): s is Section => s !== null);
  });

  /** "86 × 86 × 212 ס"מ" (רוחב × עומק × גובה), או null כשאין מידות. */
  protected readonly dimensions = computed(() => {
    const { width, depth, height } = this.product();
    const parts = [width, depth, height];
    return parts.every((n) => n === null) ? null : `${parts.map((n) => n ?? '—').join(' × ')} ס"מ`;
  });

  /** "30–45 ימי עבודה", "עד 10 ימי עבודה" או "מ-5 ימי עבודה". */
  protected readonly leadTimeText = computed(() => {
    const t = this.leadTime();
    if (!t) return '';
    if (t.min !== null && t.max !== null && t.min !== t.max) return `${t.min}–${t.max} ימי עבודה`;
    if (t.max !== null) return `עד ${t.max} ימי עבודה`;
    return `מ-${t.min} ימי עבודה`;
  });

  /** הלשונית הפעילה בפועל: הנבחרת, או הראשונה כשהנבחרת לא קיימת במוצר הזה. */
  protected readonly current = computed(() =>
    this.sections().some((s) => s.id === this.active())
      ? this.active()
      : (this.sections()[0]?.id ?? ''),
  );

  /** חצים בין הלשוניות לפי דפוס ה-Tabs של ARIA (בעברית שמאלה = הבאה), ו-Home/End לראשונה ולאחרונה. */
  protected onTabKey(event: KeyboardEvent, index: number): void {
    const count = this.sections().length;
    const next = {
      ArrowLeft: index + 1,
      ArrowRight: index - 1,
      Home: 0,
      End: count - 1,
    }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    const target = this.sections()[(next + count) % count];
    this.active.set(target.id);
    (event.currentTarget as HTMLElement).parentElement
      ?.querySelector<HTMLElement>(`#tab-${target.id}`)
      ?.focus();
  }
}
