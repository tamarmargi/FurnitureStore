import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { LayoutState } from '../../../../core/layout/layout.state';
import { SiteInfo } from '../../../../models/site.model';
import { ShowroomPage } from './showroom-page';

const FILLED: SiteInfo = {
  storeName: 'פיניש',
  address: 'הגפן 12, בית שמש',
  phone: '02-123 4567',
  openingHours: 'א׳–ה׳ 07:00–01:00\nשישי 07:00–12:00',
  showroomImages: ['/media/showroom/a.webp', '/media/showroom/b.webp'],
  topBar: [],
};

describe('ShowroomPage', () => {
  let fixture: ComponentFixture<ShowroomPage>;
  const site = signal<SiteInfo | null>(null);
  const el = () => fixture.nativeElement as HTMLElement;
  const link = (text: string) =>
    [...el().querySelectorAll<HTMLAnchorElement>('a')].find((a) => a.textContent?.trim() === text);

  /** פותח את עמוד אולם התצוגה עם פרטי החנות שניתנו. */
  async function open(info: SiteInfo | null): Promise<void> {
    site.set(info);
    TestBed.configureTestingModule({
      imports: [ShowroomPage],
      providers: [{ provide: LayoutState, useValue: { site } }],
    });
    fixture = TestBed.createComponent(ShowroomPage);
    await fixture.whenStable();
  }

  it('says the details are coming when the owner has not filled them', async () => {
    await open({ ...FILLED, address: '', phone: '', openingHours: '', showroomImages: [] });

    expect(el().querySelector('.soon')).not.toBeNull();
    expect(el().querySelector('.details')).toBeNull();
  });

  it('shows the address, hours, phone and photos', async () => {
    await open(FILLED);

    expect(el().querySelector('.details')?.textContent).toContain('הגפן 12, בית שמש');
    expect(el().querySelector('.hours')?.textContent).toBe(FILLED.openingHours);
    expect(el().querySelectorAll('.photos img').length).toBe(2);
  });

  it('links to Waze, Google Maps and a call', async () => {
    await open(FILLED);

    expect(link('ניווט ב-Waze')?.href).toContain('waze.com/ul?q=' + encodeURIComponent(FILLED.address));
    expect(link('Google Maps')?.href).toContain(encodeURIComponent(FILLED.address));
    expect(link('חייגו')?.getAttribute('href')).toBe('tel:021234567');
  });
});
