import { expect, test } from '@playwright/test';
import {
  createdTransaction,
  fakePaymentWindow,
  frameTransactionId,
  markEmails,
  sendPaidCallback,
  waitForEmail,
  waitForSearchIndex,
} from './support/helpers';
import { addSaleProductAndCheckout, fillCheckout } from './support/flows';
import { E2E } from './support/settings.cjs';

/**
 * The customer side (T-62, D83): browsing, filtering and search, a question on a product, and a full purchase from the
 * cart to the payment window, the server confirmation (a signed callback like Nedarim Plus's), the "thank you" page
 * and the confirmation email.
 */
test.describe('customer', () => {
  test('finds a product through the menu, a filter and the search', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

    await page.locator('app-main-nav').getByRole('button', { name: 'חדר שינה' }).hover();
    await page.locator('app-main-nav a.all').filter({ visible: true }).first().click();
    await expect(page).toHaveURL(/\/category\/bedroom$/);
    await expect(page.getByRole('heading', { level: 1, name: 'חדר שינה' })).toBeVisible();

    const color = page.locator('[role=main]').getByRole('button', { name: /^אגוז/ }).filter({ visible: true }).first();
    await expect(color).toHaveAttribute('aria-pressed', 'false');
    await color.click();
    await expect(color).toHaveAttribute('aria-pressed', 'true');
    await expect(page).toHaveURL(/\?.+=/);
    await expect(page.locator('[role=main] a[href^="/product/"]').first()).toBeVisible();

    await waitForSearchIndex(page.request, 'דבלין');
    const search = page.getByRole('combobox', { name: /חיפוש/ }).filter({ visible: true }).first();
    await search.fill('דבלין');
    await search.press('Enter');
    await expect(page).toHaveURL(/\/search\?q=/);
    await expect(page.locator('[role=main]').getByRole('link', { name: /דבלין/ }).first()).toBeVisible();
  });

  test('sends a question about a product', async ({ page }) => {
    await page.goto('/sale');
    await page.locator('[role=main] a[href^="/product/"]').first().click();
    await expect(page).toHaveURL(/\/product\//);

    await page.getByRole('button', { name: /יש לך שאלה על הדגם/ }).click();
    const form = page.locator('app-lead-form').filter({ visible: true }).last();
    await form.locator('input[formcontrolname=name]').fill('בדיקה אוטומטית');
    await form.locator('input[formcontrolname=email]').fill('question@e2e.test');
    await form.locator('textarea').fill('האם יש את הדגם בצבע אחר?');
    await form.locator('input[formcontrolname=consent]').check();
    await form.locator('button[type=submit]').click();
    await expect(page.getByText(/השאלה נשלחה/)).toBeVisible();
  });

  test('buys a product: cart, checkout, payment window, thank-you page and confirmation email', async ({ page }) => {
    await fakePaymentWindow(page);
    const email = `buyer-${Date.now()}@e2e.test`;

    await addSaleProductAndCheckout(page);
    await fillCheckout(page, email);
    const mark = await markEmails();
    await page.getByRole('button', { name: 'להמשך לתשלום' }).click();

    // שלב 3: חלון התשלום של העסקה שהשרת פתח, עם הסכום הנעול, מספר ההזמנה בהערה והפרטים שהוקלדו.
    await expect(page.getByRole('heading', { name: 'תשלום' })).toBeVisible();
    const transactionId = await frameTransactionId(page);
    const transaction = await createdTransaction(page.request, transactionId);
    const orderNumber = transaction.Comment.replace('הזמנה ', '');
    await expect(page.locator('.saved')).toContainText(orderNumber);
    expect(transaction.FirstName).toBe('בדיקה');
    expect(transaction.Mail).toBe(email);
    await expect(page.frameLocator('iframe[title*="נדרים פלוס"]').getByText('חלון תשלום מדומה')).toBeVisible();

    // נדרים פלוס מאשרת לשרת (callback חתום), והחלון מודיע לאתר שהתשלום הצליח.
    await sendPaidCallback(page.request, transaction);
    await page.frameLocator('iframe[title*="נדרים פלוס"]').getByRole('button', { name: 'תשלום' }).click();

    await expect(page).toHaveURL(/\/order\//);
    await expect(page.getByRole('heading', { name: 'תודה, ההזמנה שולמה!' })).toBeVisible();
    await expect(page.getByText(orderNumber).first()).toBeVisible();

    const confirmation = await waitForEmail(email, `הזמנה מספר ${orderNumber}`, mark);
    expect(confirmation).toContain(orderNumber);
    await waitForEmail(E2E.storeEmail, `הזמנה חדשה ${orderNumber}`, mark);

    // הסל התרוקן מהפריטים ששולמו.
    await page.goto('/cart');
    await expect(page.getByRole('heading', { name: 'הסל שלך' })).toBeVisible();
    await expect(page.locator('[role=main]').getByRole('link', { name: 'למבצעים' })).toBeVisible();
  });
});
