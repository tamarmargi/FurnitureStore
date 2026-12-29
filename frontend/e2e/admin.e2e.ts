import { expect, test } from '@playwright/test';
import { buyInNewBrowser } from './support/flows';
import { signInAsAdmin } from './support/helpers';

/**
 * The admin side (T-62, D83): signing in with the one-time code from the email, the dashboard, handling an order that
 * a customer just paid, adding and deleting a product, and the change log that records it.
 */
test.describe('admin', () => {
  test('signs in with the email code and sees the dashboard', async ({ page }) => {
    await signInAsAdmin(page);
    await page.goto('/admin');
    await expect(page.getByRole('heading', { name: 'לוח בקרה' })).toBeVisible();
    await expect(page.getByText('הכנסות החודש')).toBeVisible();
  });

  test('finds a paid order and moves it to production', async ({ page, browser }) => {
    const orderNumber = await buyInNewBrowser(browser);
    await signInAsAdmin(page);

    await page.goto('/admin/orders');
    await page.locator('#admin-main input[type=search]').first().fill(orderNumber);
    const link = page.locator('#admin-main').getByRole('link', { name: orderNumber, exact: true });
    await expect(link).toBeVisible();
    await link.click();

    const panel = page.locator('dialog[open]').last();
    await expect(panel.getByRole('heading', { name: `הזמנה ${orderNumber}` })).toBeVisible();
    await expect(panel.getByText('שולמה').first()).toBeVisible();
    await panel.getByRole('button', { name: 'העברה לייצור' }).click();
    await panel.getByRole('button', { name: 'אישור', exact: true }).click();
    await expect(panel.getByText('בייצור').first()).toBeVisible();
    await expect(panel.getByRole('button', { name: 'מוכנה להובלה' })).toBeVisible();
  });

  test('adds a draft product, deletes it, and the change log shows both', async ({ page }) => {
    const name = `מוצר בדיקה ${Date.now()}`;
    await signInAsAdmin(page);

    await page.goto('/admin/products/new');
    const main = page.locator('#admin-main');
    await main.getByLabel(/שם המוצר/).fill(name);
    await main.getByLabel(/מק״ט/).first().fill(`E2E-${Date.now()}`);
    await main.getByLabel('מזרנים', { exact: true }).check();
    await main.getByRole('button', { name: 'שמירת טיוטה' }).click();
    await expect(page).toHaveURL(/\/admin\/products\/\d+$/);
    await expect(main.getByRole('heading', { name })).toBeVisible();

    await main.getByRole('button', { name: 'מחיקה', exact: true }).first().click();
    await page.locator('dialog.confirm[open]').getByRole('button', { name: 'מחיקה' }).click();
    await expect(page).toHaveURL(/\/admin\/products$/);

    await page.goto('/admin/change-log');
    await expect(page.locator('#admin-main').getByText(name).first()).toBeVisible();
  });
});
