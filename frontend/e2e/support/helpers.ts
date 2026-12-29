import { APIRequestContext, expect, Page } from '@playwright/test';
import { createHmac, randomInt } from 'node:crypto';
import { readdir, readFile, stat } from 'node:fs/promises';
import { join } from 'node:path';
import { E2E } from './settings.cjs';

/** A form-encoded transaction as the site opened it in the fake Nedarim Plus. */
export interface CreatedTransaction {
  ID: string;
  Key: string;
  Amount: string;
  Param2: string;
  Comment: string;
  FirstName: string;
  Mail: string;
}

/** The email files that existed before an action: only files written after it are searched. */
export type EmailMark = ReadonlySet<string>;

/** שמות קובצי המייל שכבר קיימים, לפני פעולה ששולחת מייל. */
export async function markEmails(): Promise<EmailMark> {
  return new Set(await emailFiles());
}

/**
 * מחכה למייל לכתובת שהנושא שלו כולל את הטקסט, מבין הקבצים שנכתבו אחרי mark (כך מייל ישן באותו נושא לא נבחר),
 * ומחזיר את ה-HTML שלו.
 */
export async function waitForEmail(to: string, subject: string, mark: EmailMark): Promise<string> {
  let found: string | null = null;
  await expect
    .poll(
      async () => {
        found = await newEmail(to, subject, mark);
        return found !== null;
      },
      { timeout: 30_000, message: `email "${subject}" to ${to}` },
    )
    .toBe(true);
  return found!;
}

/** שמות הקבצים בתיקיית המיילים (ריק כשהיא עוד לא נוצרה). */
async function emailFiles(): Promise<string[]> {
  try {
    return await readdir(E2E.emailsDir);
  } catch {
    return [];
  }
}

/** המייל החדש ביותר שמתאים ולא היה ב-mark, או null. */
async function newEmail(to: string, subject: string, mark: EmailMark): Promise<string | null> {
  const names = (await emailFiles()).filter((name) => !mark.has(name));
  const files = await Promise.all(
    names.map(async (name) => ({ path: join(E2E.emailsDir, name), time: (await stat(join(E2E.emailsDir, name))).mtimeMs })),
  );
  for (const file of files.sort((a, b) => b.time - a.time)) {
    const html = await readFile(file.path, 'utf8');
    if (html.includes(`<!-- To: ${to} -->`) && (html.match(/<!-- Subject: (.*) -->/)?.[1] ?? '').includes(subject)) return html;
  }
  return null;
}

/**
 * מחכה שהחיפוש ב-API מוצא את הטקסט: אינדקס ה-Full-Text מתעדכן ברקע אחרי שנתוני הבדיקה נוצרו, ובמסד חדש זה לוקח
 * עד דקה.
 */
export async function waitForSearchIndex(request: APIRequestContext, text: string): Promise<void> {
  await expect
    .poll(
      async () => {
        const response = await request.get(`${E2E.apiUrl}/api/products/suggest?q=${encodeURIComponent(text)}`);
        return response.ok() && (await response.text()).includes(text);
      },
      { timeout: 90_000, intervals: [1000, 2000, 3000], message: `search index finds "${text}"` },
    )
    .toBe(true);
}

/** העסקה שהאתר פתח בנדרים פלוס המדומה. */
export async function createdTransaction(request: APIRequestContext, id: string): Promise<CreatedTransaction> {
  const response = await request.get(`${E2E.fakeNedarimUrl}/__created/${id}`);
  expect(response.ok()).toBe(true);
  return (await response.json()) as CreatedTransaction;
}

/**
 * שולח ל-API את ה-callback שנדרים פלוס הייתה שולחת אחרי תשלום מוצלח בחלון: JSON בפורמט של חלון התשלום, חתום
 * ב-HMAC-SHA256 על timestamp + "." + הגוף, עם הסכום והטוקן שהאתר שלח כשפתח את העסקה.
 */
export async function sendPaidCallback(request: APIRequestContext, transaction: CreatedTransaction, installments = 3) {
  const body = JSON.stringify({
    Status: 'OK',
    ID: String(randomInt(1_000_000_000, 2_000_000_000)),
    CreatedTransactionId: transaction.ID,
    Confirmation: '0123456',
    Amount: transaction.Amount,
    Tashloumim: String(installments),
    Param2: transaction.Param2,
    PaymentMethod: 'Card',
    LastNum: '4580',
  });
  const timestamp = String(Math.floor(Date.now() / 1000));
  const signature = createHmac('sha256', E2E.webhookSecret).update(`${timestamp}.${body}`).digest('hex');
  const response = await request.post(`${E2E.apiUrl}/api/payments/nedarim/callback?created=${transaction.ID}`, {
    data: body,
    headers: {
      'Content-Type': 'application/json',
      'X-Nedarim-Timestamp': timestamp,
      'X-Nedarim-Signature': `v1=${signature}`,
    },
  });
  expect(response.status()).toBe(200);
}

/**
 * מחליף את חלון התשלום של נדרים פלוס בדף מדומה מאותה כתובת (כך ההודעות מגיעות מ-https://www.matara.pro, כמו
 * באמת): הוא מודיע שהוא מוכן ומה הגובה שלו, וכפתור "תשלום" שולח TransactionResponse מוצלח לאתר.
 */
export async function fakePaymentWindow(page: Page): Promise<void> {
  await page.route('https://www.matara.pro/nedarimplus/iframe/v3/**', (route) =>
    route.fulfill({
      contentType: 'text/html; charset=utf-8',
      body: `<!doctype html><html lang="he" dir="rtl"><body style="font-family:sans-serif">
        <p>חלון תשלום מדומה</p>
        <button id="pay" type="button">תשלום</button>
        <script>
          parent.postMessage({ Name: 'Ready', Value: { Version: 3 } }, '*');
          parent.postMessage({ Name: 'Height', Value: 320 }, '*');
          document.getElementById('pay').addEventListener('click', () =>
            parent.postMessage({ Name: 'TransactionResponse', Value: { Status: 'OK', ID: '1', PaymentMethod: 'Card' } }, '*'));
        </script></body></html>`,
    }),
  );
}

/** מזהה העסקה מכתובת חלון התשלום שבדף. */
export async function frameTransactionId(page: Page): Promise<string> {
  const src = await page.locator('iframe[title*="נדרים פלוס"]').getAttribute('src');
  const id = new URL(src!).searchParams.get('TransactionId');
  expect(id).toBeTruthy();
  return id!;
}

/** סיסמת המנהלת בבדיקות (נקבעת מחדש בכל הרצה דרך איפוס סיסמה). */
export const ADMIN_PASSWORD = 'E2eAdmin!2026';

/**
 * מחבר את המנהלת: קובע סיסמה דרך קישור האיפוס שבמייל, נכנס בעמוד ההתחברות, ומקליד את הקוד החד-פעמי מהמייל.
 */
export async function signInAsAdmin(page: Page): Promise<void> {
  const request = page.request;
  const resetMark = await markEmails();
  expect((await request.post(`${E2E.apiUrl}/api/account/forgot-password`, { data: { email: E2E.adminEmail } })).status()).toBe(202);
  const reset = await waitForEmail(E2E.adminEmail, 'איפוס סיסמה', resetMark);
  const link = new URL(reset.match(/href="([^"]*reset-password[^"]*)"/)![1].replaceAll('&amp;', '&'));
  const resetResponse = await request.post(`${E2E.apiUrl}/api/account/reset-password`, {
    data: { userId: Number(link.searchParams.get('uid')), token: link.searchParams.get('token'), newPassword: ADMIN_PASSWORD },
  });
  expect(resetResponse.ok()).toBe(true);

  await page.goto('/account/login');
  await page.locator('#login-email').fill(E2E.adminEmail);
  await page.locator('#login-password').fill(ADMIN_PASSWORD);
  const codeMark = await markEmails();
  await page.locator('app-login-form button[type=submit]').first().click();
  await expect(page.locator('#login-code')).toBeVisible();
  const codeEmail = await waitForEmail(E2E.adminEmail, 'קוד כניסה', codeMark);
  await page.locator('#login-code').fill(codeEmail.match(/>(\d{6})</)![1]);
  await page.locator('app-login-form button[type=submit]').first().click();
  await page.waitForURL((url) => !url.pathname.startsWith('/account/login'));
}
