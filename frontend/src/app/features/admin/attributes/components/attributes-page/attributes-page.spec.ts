import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AdminAttributesApiService } from '../../../../../services/admin-attributes-api.service';
import { AttributesPage } from './attributes-page';

describe('AttributesPage', () => {
  let fixture: ComponentFixture<AttributesPage>;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [AttributesPage],
      providers: [
        provideRouter([]),
        {
          provide: AdminAttributesApiService,
          useValue: {
            list: () =>
              of([
                { id: 4, code: 'color', name: 'צבע ריפוד', dataType: 'Option', unit: null, isActive: true, optionCount: 8, categoryCount: 2, productCount: 30, rowVersion: 'a' },
                { id: 5, code: 'seats', name: 'מספר מושבים', dataType: 'Number', unit: 'מושבים', isActive: false, optionCount: 0, categoryCount: 1, productCount: 0, rowVersion: 'b' },
              ]),
          },
        },
      ],
    });
    fixture = TestBed.createComponent(AttributesPage);
    await fixture.whenStable();
  });

  it('lists every attribute with its type, counts and whether it is hidden', () => {
    const rows = [...el().querySelectorAll('tbody tr')];

    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('בחירה מרשימה');
    expect(rows[0].textContent).toContain('30');
    expect(rows[1].textContent).toContain('מספר · מושבים');
    expect(rows[1].querySelector('.tag')?.textContent).toBe('מוסתר');
    expect(rows[1].querySelectorAll('td')[1].textContent?.trim()).toBe('—');
  });
});
