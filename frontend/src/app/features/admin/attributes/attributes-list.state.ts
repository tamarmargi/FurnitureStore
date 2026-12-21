import { inject, Injectable, signal } from '@angular/core';
import { AdminAttributeListItem } from '../../../models/admin-category.model';
import { AdminAttributesApiService } from '../../../services/admin-attributes-api.service';

/**
 * The attribute library list (T-49 client, D37, D63). The library is small and the server returns it whole, in its
 * own order (no paging or filtering to run); the side panel reloads it after every change.
 */
@Injectable()
export class AttributesListState {
  private readonly api = inject(AdminAttributesApiService);

  readonly items = signal<AdminAttributeListItem[] | null>(null);
  readonly failed = signal(false);

  /** טוען את כל הספרייה. */
  constructor() {
    this.reload();
  }

  /** טוען שוב את הרשימה (אחרי שמירה או מחיקה בחלון הצד). */
  reload(): void {
    this.failed.set(false);
    this.api.list().subscribe({
      next: (items) => this.items.set(items),
      error: () => this.failed.set(true),
    });
  }
}
