import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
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
});
