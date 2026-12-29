import { Browser, expect, Page } from '@playwright/test';
import { createdTransaction, fakePaymentWindow, frameTransactionId, sendPaidCallback } from './helpers';

/** מילוי טופס הקופה בפרטים תקינים. */
export async function fillCheckout(page: Page, email: string): Promise<void> {
  await page.locator('#co-first').fill('בדיקה');
  await page.locator('#co-last').fill('אוטומטית');
  await page.locator('#co-phone').fill('0501234567');
  await page.locator('#co-email').fill(email);
  await page.locator('#co-city').fill('בני ברק');
  await page.locator('#co-street').fill('רבי עקיבא 10');
  await page.locator('input[formcontrolname=acceptTerms]').check();
}

/** מוסיף לסל את המוצר הראשון בעמוד המבצעים ועובר לקופה. */
export async function addSaleProductAndCheckout(page: Page): Promise<void> {
  await page.goto('/sale');
  await page.locator('[role=main] a[href^="/product/"]').first().click();
  await expect(page).toHaveURL(/\/product\//);
  const addToCart = page.getByRole('button', { name: /הוספה לסל/ });
  await expect(addToCart).toBeEnabled();
  await addToCart.click();
  await page.getByRole('link', { name: 'לסל הקניות' }).filter({ visible: true }).click();
  await expect(page).toHaveURL(/\/cart$/);
  await page.locator('[role=main]').getByRole('link', { name: 'להמשך הזמנה' }).first().click();
  await expect(page).toHaveURL(/\/checkout$/);
}

/**
 * קנייה שלמה בדפדפן נפרד (לבדיקות הניהול): סל, קופה, חלון תשלום מדומה ו-callback חתום. מחזיר את מספר ההזמנה
 * אחרי שעמוד ההזמנה אמר שהיא שולמה.
 */
export async function buyInNewBrowser(browser: Browser): Promise<string> {
  const context = await browser.newContext({ locale: 'he-IL', baseURL: 'http://localhost:4300' });
  try {
    const page = await context.newPage();
    await fakePaymentWindow(page);
    await addSaleProductAndCheckout(page);
    await fillCheckout(page, `admin-flow-${Date.now()}@e2e.test`);
    await page.getByRole('button', { name: 'להמשך לתשלום' }).click();
    const transaction = await createdTransaction(page.request, await frameTransactionId(page));
    await sendPaidCallback(page.request, transaction);
    await page.frameLocator('iframe[title*="נדרים פלוס"]').getByRole('button', { name: 'תשלום' }).click();
    await expect(page.getByRole('heading', { name: 'תודה, ההזמנה שולמה!' })).toBeVisible();
    return transaction.Comment.replace('הזמנה ', '');
  } finally {
    await context.close();
  }
}
