import { CanDeactivateFn } from '@angular/router';

/** A page that may hold unsaved changes (forms in the admin area, D61). */
export interface HasUnsavedChanges {
  /** true = אפשר לצאת; Promise כשצריך לשאול בחלון האישור (D71). */
  canLeave(): boolean | Promise<boolean>;
}

/** שואל לפני יציאה מטופס עם שינויים שלא נשמרו. */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = (page) => page.canLeave();
