import { TestBed } from '@angular/core/testing';
import { Observable, of, Subject, throwError } from 'rxjs';
import { CurrentUser } from '../models/user.model';
import { AccountApiService } from '../services/account-api.service';
import { AuthService } from './auth.service';

const RACHEL: CurrentUser = { id: 1, fullName: 'רחל', email: 'r@b.co', phone: null, isAdmin: false };
const SARAH: CurrentUser = { id: 2, fullName: 'שרה', email: 's@b.co', phone: null, isAdmin: false };

describe('AuthService', () => {
  let me: () => Observable<CurrentUser>;
  let auth: AuthService;

  beforeEach(() => {
    sessionStorage.clear();
    me = () => of(RACHEL);
    TestBed.configureTestingModule({
      providers: [
        {
          provide: AccountApiService,
          useValue: { me: () => me(), logout: () => of(undefined) },
        },
      ],
    });
    auth = TestBed.inject(AuthService);
  });

  it('knows who is signed in once the server answered', () => {
    expect(auth.known()).toBe(false);

    auth.load();

    expect(auth.known()).toBe(true);
    expect(auth.currentUser()).toEqual(RACHEL);
  });

  it('knows a guest is not signed in', () => {
    me = () => throwError(() => new Error('401'));

    auth.load();

    expect(auth.known()).toBe(true);
    expect(auth.isSignedIn()).toBe(false);
  });

  it('keeps a sign-in that happened while an older answer was on its way', () => {
    const slow = new Subject<CurrentUser>();
    me = () => slow;

    auth.load();
    auth.signedIn(SARAH);
    slow.error(new Error('401'));

    expect(auth.currentUser()).toEqual(SARAH);
  });

  it('forgets the checkout details of the tab on sign-out or when another person signs in', () => {
    auth.signedIn(RACHEL);
    sessionStorage.setItem('checkout-draft', '{"firstName":"רחל"}');
    sessionStorage.setItem('checkout-order', '{}');

    auth.signedIn(SARAH);
    expect(sessionStorage.getItem('checkout-draft')).toBeNull();

    sessionStorage.setItem('checkout-draft', '{"firstName":"שרה"}');
    auth.signOut().subscribe();
    expect(auth.isSignedIn()).toBe(false);
    expect(sessionStorage.getItem('checkout-draft')).toBeNull();
  });

  it("keeps a guest's draft when that guest signs in", () => {
    auth.load();
    auth.markSignedOut();
    sessionStorage.setItem('checkout-draft', '{"firstName":"אורח"}');

    auth.signedIn(SARAH);

    expect(sessionStorage.getItem('checkout-draft')).not.toBeNull();
  });
});
