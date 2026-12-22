import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { AuthService } from '../../../../../core/auth.service';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AddAdminUserRequest, AdminUser } from '../../../../../models/admin-user.model';
import { AdminUsersApiService } from '../../../../../services/admin-users-api.service';
import { checkNewAdmin, serverField, UsersPage, userState } from './users-page';

/** מנהל לבדיקה. */
function admin(id: number, overrides: Partial<AdminUser> = {}): AdminUser {
  return {
    id,
    fullName: `מנהלת ${id}`,
    email: `admin${id}@example.com`,
    hasPassword: true,
    lockedOutUntil: null,
    isCurrentUser: false,
    createdAt: '2026-12-01T10:00:00Z',
    ...overrides,
  };
}

describe('admin user helpers', () => {
  it('says whether an admin is locked, waiting for a password, or active', () => {
    const now = new Date('2026-12-22T10:00:00Z');
    expect(userState(admin(1, { lockedOutUntil: '2026-12-22T10:15:00Z' }), now)).toEqual({ label: expect.stringContaining('נעול עד'), warn: true });
    expect(userState(admin(1, { lockedOutUntil: '2026-12-22T09:00:00Z' }), now)).toEqual({ label: 'פעיל', warn: false });
    expect(userState(admin(1, { hasPassword: false }), now)).toEqual({ label: 'ממתין לקביעת סיסמה', warn: true });
  });

  it('needs a name of 2–100 characters and an email', () => {
    expect(checkNewAdmin('ד', 'a@b.co')?.field).toBe('name');
    expect(checkNewAdmin('א'.repeat(101), 'a@b.co')?.message).toBe('השם ארוך מדי.');
    expect(checkNewAdmin('דנה', 'not-an-email')?.field).toBe('email');
    expect(checkNewAdmin(' דנה ', ' dana@example.com ')).toBeNull();
  });

  it('marks a field only for a field error from the server', () => {
    expect(serverField(new ApiError(422, 'x', null, { Email: ['x'] }, null, null))).toBe('email');
    expect(serverField(new ApiError(400, 'x', null, { FullName: ['x'] }, null, null))).toBe('name');
    expect(serverField(new ApiError(403, 'אין לך עוד הרשאת ניהול.', null, {}, null, null))).toBeNull();
    expect(serverField(new Error('network'))).toBeNull();
  });
});

describe('UsersPage', () => {
  let fixture: ComponentFixture<UsersPage>;
  let users: AdminUser[];
  let lists: number;
  let added: AddAdminUserRequest[];
  let add: (r: AddAdminUserRequest) => Observable<AdminUser>;
  let invites: number[];
  let removed: number[];
  let unlocked: number[];
  let remove: (id: number) => Observable<void>;
  let confirmed: boolean;
  let signOuts: number;
  let toast: ReturnType<typeof vi.fn>;
  let navigations: unknown[][];
  const el = () => fixture.nativeElement as HTMLElement;
  const rows = () => [...el().querySelectorAll('tbody tr')];
  const button = (row: Element, text: string) =>
    [...row.querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.trim() === text);

  beforeEach(async () => {
    users = [admin(1, { isCurrentUser: true }), admin(2, { hasPassword: false }), admin(3)];
    lists = 0;
    added = [];
    invites = [];
    removed = [];
    unlocked = [];
    confirmed = true;
    signOuts = 0;
    navigations = [];
    toast = vi.fn();
    add = (r) => of(admin(4, { fullName: r.fullName, email: r.email, hasPassword: false }));
    remove = (id) => {
      removed.push(id);
      return of(undefined);
    };
    vi.spyOn(window, 'confirm').mockImplementation(() => confirmed);
    TestBed.configureTestingModule({
      imports: [UsersPage],
      providers: [
        provideRouter([]),
        {
          provide: AdminUsersApiService,
          useValue: {
            list: () => {
              lists++;
              return of(users);
            },
            add: (r: AddAdminUserRequest) => {
              added.push(r);
              return add(r);
            },
            resendInvite: (id: number) => {
              invites.push(id);
              return of(admin(id, { hasPassword: false }));
            },
            remove: (id: number) => remove(id),
            unlock: (id: number) => {
              unlocked.push(id);
              return of(admin(id));
            },
          },
        },
        {
          provide: AuthService,
          useValue: {
            signOut: () => {
              signOuts++;
              return of(undefined);
            },
          },
        },
        { provide: ToastService, useValue: { show: toast } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation((commands) => {
      navigations.push(commands as unknown[]);
      return Promise.resolve(true);
    });
    fixture = TestBed.createComponent(UsersPage);
    await fixture.whenStable();
  });

  afterEach(() => vi.restoreAllMocks());

  /** ממלא שדה בטופס ההוספה. */
  async function type(id: string, value: string): Promise<void> {
    const input = el().querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  /** שולח את טופס ההוספה. */
  async function submit(): Promise<void> {
    el().querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  it('lists the admins with the right actions for each', () => {
    const [me, waiting, active] = rows();
    expect(me.textContent).toContain('(החשבון שלך)');
    expect(button(me, 'הסרת הרשאה')).toBeUndefined();
    expect(button(me, 'ניתוק מכל המכשירים')).toBeDefined();
    // Waiting for a password: resend, but no unlock (it would cancel the invite link).
    expect(waiting.querySelector('.tag')?.textContent).toBe('ממתין לקביעת סיסמה');
    expect(button(waiting, 'שליחת ההזמנה שוב')).toBeDefined();
    expect(button(waiting, 'ביטול נעילה וניתוק')).toBeUndefined();
    expect(button(active, 'ביטול נעילה וניתוק')).toBeDefined();
    expect(button(active, 'הסרת הרשאה')!.disabled).toBe(false);
  });

  it('adds an admin with a trimmed name and email, clears the form, reloads and says so', async () => {
    await type('new-admin-name', ' דנה כהן ');
    await type('new-admin-email', ' dana@example.com ');
    await submit();

    expect(added).toEqual([{ fullName: 'דנה כהן', email: 'dana@example.com' }]);
    expect(el().querySelector<HTMLInputElement>('#new-admin-name')!.value).toBe('');
    expect(el().querySelector<HTMLInputElement>('#new-admin-email')!.value).toBe('');
    expect(lists).toBe(2);
    expect(toast).toHaveBeenCalledWith('דנה כהן נוסף/ה. נשלח מייל לקביעת סיסמה.');
    expect(document.activeElement?.id).toBe('new-admin-name');
  });

  it('says "sent again" when the email belongs to an admin already in the list', async () => {
    add = () => of(admin(2, { hasPassword: false }));
    await type('new-admin-name', 'מנהלת 2');
    await type('new-admin-email', 'admin2@example.com');
    await submit();
    expect(toast).toHaveBeenCalledWith('מנהלת 2 כבר ברשימה. נשלח שוב מייל לקביעת סיסמה.');
  });

  it('checks the form before sending, and clears the mark when she fixes the field', async () => {
    await submit();
    expect(added).toEqual([]);
    const name = el().querySelector('#new-admin-name')!;
    expect(name.getAttribute('aria-invalid')).toBe('true');
    expect(name.getAttribute('aria-describedby')).toBe('new-admin-error');
    expect(document.activeElement).toBe(name);

    await type('new-admin-name', 'דנה');
    expect(name.hasAttribute('aria-invalid')).toBe(false);
  });

  it('marks the email field and moves the focus there when the server refuses it, after the form unlocks', async () => {
    const reply = new Subject<AdminUser>();
    add = () => reply;
    await type('new-admin-name', 'דנה');
    await type('new-admin-email', 'admin3@example.com');
    await submit();
    expect(el().querySelector<HTMLFieldSetElement>('fieldset')!.disabled).toBe(true);

    reply.error(new ApiError(422, 'x', null, { Email: ['המייל הזה כבר שייך למנהל.'] }, null, null));
    await fixture.whenStable();
    expect(el().querySelector('#new-admin-error')?.textContent).toBe('המייל הזה כבר שייך למנהל.');
    expect(el().querySelector('#new-admin-email')!.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement?.id).toBe('new-admin-email');
  });

  it('does not mark a field when she lost admin rights (403)', async () => {
    add = () => throwError(() => new ApiError(403, 'אין לך עוד הרשאת ניהול.', null, {}, null, null));
    await type('new-admin-name', 'דנה');
    await type('new-admin-email', 'dana@example.com');
    await submit();
    expect(el().querySelector('#new-admin-error')?.textContent).toBe('אין לך עוד הרשאת ניהול.');
    expect(el().querySelector('[aria-invalid="true"]')).toBeNull();
  });

  it('sends a second form only after the first one answers', async () => {
    const reply = new Subject<AdminUser>();
    add = () => reply;
    await type('new-admin-name', 'דנה');
    await type('new-admin-email', 'dana@example.com');
    (fixture.componentInstance as unknown as { add(): void }).add();
    (fixture.componentInstance as unknown as { add(): void }).add();
    expect(added.length).toBe(1);
  });

  it('sends the invite again through its own action (never the add request), once while it runs', async () => {
    const reply = new Subject<AdminUser>();
    TestBed.inject(AdminUsersApiService).resendInvite = (id: number) => {
      invites.push(id);
      return reply;
    };
    button(rows()[1], 'שליחת ההזמנה שוב')!.click();
    button(rows()[1], 'שליחת ההזמנה שוב')!.click();
    reply.next(admin(2, { hasPassword: false }));
    reply.complete();
    await fixture.whenStable();
    expect(invites).toEqual([2]);
    expect(added).toEqual([]);
    expect(toast).toHaveBeenCalledWith('נשלח שוב מייל לקביעת סיסמה ל-מנהלת 2.');
  });

  it('removes and unlocks only after she confirms, and shows a refusal from the server then reloads', async () => {
    const active = rows()[2];
    confirmed = false;
    button(active, 'הסרת הרשאה')!.click();
    button(active, 'ביטול נעילה וניתוק')!.click();
    expect(removed).toEqual([]);
    expect(unlocked).toEqual([]);

    confirmed = true;
    button(active, 'ביטול נעילה וניתוק')!.click();
    await fixture.whenStable();
    expect(unlocked).toEqual([3]);
    expect(signOuts).toBe(0);

    remove = () => throwError(() => new ApiError(404, 'המנהל לא נמצא.', null, {}, null, null));
    const before = lists;
    button(rows()[2], 'הסרת הרשאה')!.click();
    await fixture.whenStable();
    expect(el().querySelector('.action-error')?.textContent).toBe('המנהל לא נמצא.');
    expect(lists).toBe(before + 1);
  });

  it('on her own row, signs her out here too and sends her to sign in again', async () => {
    button(rows()[0], 'ניתוק מכל המכשירים')!.click();
    await fixture.whenStable();
    expect(window.confirm).toHaveBeenCalledWith(expect.stringContaining('כולל המסך הזה'));
    expect(unlocked).toEqual([1]);
    expect(signOuts).toBe(1);
    expect(navigations.at(-1)).toEqual(['/account/login']);
  });
});
