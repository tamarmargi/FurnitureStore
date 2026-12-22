import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ContentPage } from './content-page';

describe('ContentPage', () => {
  it('links to the four parts of the content screen', async () => {
    TestBed.configureTestingModule({ imports: [ContentPage], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ContentPage);
    await fixture.whenStable();
    const links = [...(fixture.nativeElement as HTMLElement).querySelectorAll('nav a')];

    expect(links.map((a) => a.textContent?.trim())).toEqual(['פרטי החנות', 'פס עליון', 'באנרים', 'עמודי תוכן']);
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['/store', '/top-bar', '/banners', '/pages']);
  });
});
