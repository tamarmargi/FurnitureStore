import { CanDeactivateFn } from '@angular/router';

/** A page that may hold unsaved changes (forms in the admin area, D61). */
export interface HasUnsavedChanges {
  canLeave(): boolean;
}

/** שואל לפני יציאה מטופס עם שינויים שלא נשמרו. */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = (page) => page.canLeave();
