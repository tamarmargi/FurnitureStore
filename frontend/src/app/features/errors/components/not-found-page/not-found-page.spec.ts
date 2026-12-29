import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { NotFoundPage } from './not-found-page';

describe('NotFoundPage', () => {
  it('answers 404 when rendered on the server', () => {
    const response: ResponseInit = {};
    TestBed.configureTestingModule({
      imports: [NotFoundPage],
      providers: [provideRouter([]), { provide: RESPONSE_INIT, useValue: response }],
    });

    TestBed.createComponent(NotFoundPage);

    expect(response.status).toBe(404);
  });

  it('keeps its own title when the router binds the missing route data as undefined', async () => {
    TestBed.configureTestingModule({ imports: [NotFoundPage], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(NotFoundPage);
    fixture.componentRef.setInput('pageTitle', undefined);

    await fixture.whenStable();

    expect(TestBed.inject(Title).getTitle()).toContain('העמוד לא נמצא');
  });
});
