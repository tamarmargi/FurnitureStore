import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { PagesTab } from './pages-tab';

describe('PagesTab', () => {
  let fixture: ComponentFixture<PagesTab>;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [PagesTab],
      providers: [
        provideRouter([]),
        {
          provide: AdminContentApiService,
          useValue: {
            listPages: () =>
              of([
                { slug: 'about', title: 'אודות', isEmpty: false, updatedAt: '2026-12-01T10:00:00Z', updatedBy: 'מנהלת' },
                { slug: 'terms', title: 'תקנון', isEmpty: true, updatedAt: '2026-12-01T10:00:00Z', updatedBy: null },
              ]),
          },
        },
      ],
    });
    fixture = TestBed.createComponent(PagesTab);
    await fixture.whenStable();
  });

  it('lists the pages, links each to its editor, and marks an empty one as hidden', () => {
    const rows = [...el().querySelectorAll('tbody tr')];
    expect(rows[0].querySelector('th a')?.getAttribute('href')).toBe('/about');
    expect(rows[0].querySelector('td a')?.getAttribute('href')).toBe('/page/about');
    expect(rows[1].querySelector('.tag')?.textContent).toBe('ריק — לא מוצג באתר');
  });
});
