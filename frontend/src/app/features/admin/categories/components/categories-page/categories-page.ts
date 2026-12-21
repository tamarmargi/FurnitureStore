import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCategoryNode } from '../../../../../models/admin-product.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { moveItem } from '../../../../../shared/move-item';
import { CategoryOption, categoryOptions } from '../../../products/product-labels';

/** The deepest a category may be (D36: e.g. dining › chairs › wooden chairs). */
export const MAX_CATEGORY_LEVEL = 3;

/** מחזיר את המזהים של קטגוריה ושל כל הצאצאים שלה. */
export function subtreeIds(node: AdminCategoryNode): Set<number> {
  return new Set([node.id, ...node.children.flatMap((c) => [...subtreeIds(c)])]);
}

/** כמה רמות יש בתת-העץ של קטגוריה, כולל היא עצמה (קטגוריה בלי ילדים = 1). */
export function heightOf(node: AdminCategoryNode): number {
  return 1 + Math.max(0, ...node.children.map(heightOf));
}

/** מחפש קטגוריה בעץ לפי המזהה. */
export function findNode(nodes: readonly AdminCategoryNode[], id: number): AdminCategoryNode | null {
  for (const node of nodes) {
    if (node.id === id) return node;
    const found = findNode(node.children, id);
    if (found) return found;
  }
  return null;
}

/**
 * The categories screen, /admin/categories (T-43 client, F27, D36, D62): the whole tree, hidden categories too, with
 * the product count and whether each shows in the menu. The order (the menu's order) changes with the arrow buttons
 * or by dragging a category among its siblings. A category is deleted after a confirm window; when it has products,
 * subcategories or coupons the admin picks a category to move them to.
 */
@Component({
  selector: 'app-categories-page',
  imports: [RouterLink, NgTemplateOutlet],
  templateUrl: './categories-page.html',
  styleUrl: './categories-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoriesPage {
  private readonly api = inject(AdminCategoriesApiService);
  private readonly toast = inject(ToastService);
  private readonly deleteDialog = viewChild<ElementRef<HTMLDialogElement>>('deleteDialog');
  protected readonly maxLevel = MAX_CATEGORY_LEVEL;

  protected readonly tree = signal<AdminCategoryNode[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly moving = signal(false);
  /** The category being dragged and the one it is over (siblings only). */
  protected readonly dragging = signal<AdminCategoryNode | null>(null);
  protected readonly over = signal<number | null>(null);

  protected readonly toDelete = signal<AdminCategoryNode | null>(null);
  protected readonly target = signal<number | null>(null);
  protected readonly deleting = signal(false);
  protected readonly deleteError = signal<string | null>(null);

  /**
   * The categories the deleted one's contents can move to: any category outside its own subtree; when it has
   * subcategories, only where they still fit within three levels (the server checks the same).
   */
  protected readonly targets = computed<CategoryOption[]>(() => {
    const node = this.toDelete();
    const tree = this.tree();
    if (!node || !tree) return [];
    const excluded = subtreeIds(node);
    const childHeight = heightOf(node) - 1;
    return categoryOptions(tree).filter(
      (c) => !excluded.has(c.id) && (childHeight === 0 || c.depth + 1 + childHeight <= MAX_CATEGORY_LEVEL),
    );
  });
  /** The category to delete has something that must move (products or subcategories; coupons the server checks). */
  protected readonly needsTarget = computed(() => {
    const node = this.toDelete();
    return !!node && (node.productCount > 0 || node.children.length > 0);
  });

  /** טוען את העץ. */
  constructor() {
    this.load();
  }

  /** טוען את עץ הקטגוריות מהשרת. */
  protected load(): void {
    this.failed.set(false);
    this.api.tree().subscribe({
      next: (tree) => this.tree.set(tree),
      error: () => this.failed.set(true),
    });
  }

  /** האחים של קטגוריה (כולל היא עצמה), לפי הסדר. */
  protected siblingsOf(node: AdminCategoryNode): AdminCategoryNode[] {
    const tree = this.tree() ?? [];
    return node.parentId === null ? tree : (findNode(tree, node.parentId)?.children ?? []);
  }

  /** מזיז קטגוריה מקום אחד למעלה או למטה בין האחים שלה. */
  protected move(node: AdminCategoryNode, by: -1 | 1): void {
    const siblings = this.siblingsOf(node);
    const index = siblings.findIndex((s) => s.id === node.id);
    this.saveOrder(node.parentId, moveItem(siblings, index, index + by).map((s) => s.id));
  }

  /** מתחיל גרירה של קטגוריה. */
  protected onDragStart(node: AdminCategoryNode, event: DragEvent): void {
    event.stopPropagation();
    this.dragging.set(node);
    event.dataTransfer?.setData('text/plain', String(node.id));
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
  }

  /** מאפשר שחרור רק על אחת מהאחיות של הקטגוריה הנגררת. */
  protected onDragOver(node: AdminCategoryNode, event: DragEvent): void {
    const dragged = this.dragging();
    if (!dragged || dragged.parentId !== node.parentId) return;
    event.preventDefault();
    event.stopPropagation();
    this.over.set(node.id);
  }

  /**
   * משחרר את הקטגוריה הנגררת במקום של זו שמתחתיה. שחרור על קטגוריה ברמה אחרת (למשל ילד של אחות) לא מטופל כאן,
   * ועולה לקטגוריה שמעליו — שהיא האחות.
   */
  protected onDrop(node: AdminCategoryNode, event: DragEvent): void {
    const dragged = this.dragging();
    if (!dragged || dragged.parentId !== node.parentId) return;
    event.preventDefault();
    event.stopPropagation();
    this.onDragEnd();
    if (dragged.id === node.id) return;
    const siblings = this.siblingsOf(node);
    const from = siblings.findIndex((s) => s.id === dragged.id);
    const to = siblings.findIndex((s) => s.id === node.id);
    this.saveOrder(node.parentId, moveItem(siblings, from, to).map((s) => s.id));
  }

  /** מסיים גרירה. */
  protected onDragEnd(): void {
    this.dragging.set(null);
    this.over.set(null);
  }

  /** פותח את חלון המחיקה של קטגוריה. */
  protected askDelete(node: AdminCategoryNode): void {
    this.toDelete.set(node);
    this.target.set(null);
    this.deleteError.set(null);
    this.deleteDialog()?.nativeElement.showModal();
  }

  /** סוגר את חלון המחיקה (לא בזמן שהמחיקה רצה). */
  protected closeDelete(): void {
    if (this.deleting()) return;
    this.deleteDialog()?.nativeElement.close();
    this.toDelete.set(null);
  }

  /** Escape בזמן המחיקה לא סוגר את החלון. */
  protected onDeleteCancel(event: Event): void {
    if (this.deleting()) event.preventDefault();
    else this.toDelete.set(null);
  }

  /** מוחק את הקטגוריה (ומעביר את מה שבה ליעד, אם נבחר), וטוען את העץ מחדש. */
  protected confirmDelete(): void {
    const node = this.toDelete();
    if (!node || this.deleting()) return;
    if (this.needsTarget() && this.target() === null) {
      this.deleteError.set('יש לבחור לאן להעביר את המוצרים ותתי-הקטגוריות.');
      return;
    }
    this.deleting.set(true);
    this.deleteError.set(null);
    this.api.delete(node.id, node.rowVersion, this.target()).subscribe({
      next: () => {
        this.deleting.set(false);
        this.closeDelete();
        this.toast.show(`הקטגוריה "${node.name}" נמחקה.`);
        this.load();
      },
      error: (error: unknown) => {
        this.deleting.set(false);
        if (error instanceof ApiError && error.status === 409) {
          this.closeDelete();
          this.toast.show('הקטגוריה השתנתה בינתיים. העץ נטען מחדש; נסו שוב.');
          this.load();
          return;
        }
        this.deleteError.set(
          error instanceof ApiError ? (Object.values(error.errors).flat()[0] ?? error.title) : 'המחיקה נכשלה.',
        );
      },
    });
  }

  /** שומר סדר חדש לאחים; בהתנגשות מציג את העץ העדכני. */
  private saveOrder(parentId: number | null, ids: number[]): void {
    if (this.moving()) return;
    this.moving.set(true);
    this.api.reorder(parentId, ids).subscribe({
      next: (tree) => {
        this.moving.set(false);
        this.tree.set(tree);
      },
      error: (error: unknown) => {
        this.moving.set(false);
        const current = error instanceof ApiError ? (error.body as { current?: AdminCategoryNode[] } | null)?.current : null;
        if (current) this.tree.set(current);
        this.toast.show(current ? 'הקטגוריות השתנו בינתיים. מוצג הסדר העדכני.' : 'שמירת הסדר נכשלה. נסו שוב.');
      },
    });
  }
}
