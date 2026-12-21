import { CanDeactivateFn } from '@angular/router';
import { HasUnsavedChanges } from './components/product-edit-page/product-edit-page';

/** שואל לפני יציאה מטופס עם שינויים שלא נשמרו (D61). */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = (page) => page.canLeave();
