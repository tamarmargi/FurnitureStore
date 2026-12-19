import { HttpErrorResponse } from '@angular/common/http';
import { toApiError } from './api-error';

describe('toApiError', () => {
  it('reads title, validation errors and traceId from ProblemDetails', () => {
    const error = toApiError(
      new HttpErrorResponse({
        status: 400,
        error: {
          title: 'הקלט אינו תקין.',
          errors: { phone: ['מספר טלפון לא תקין'], other: 'not-an-array' },
          traceId: '00-abc',
        },
      }),
    );

    expect(error.status).toBe(400);
    expect(error.title).toBe('הקלט אינו תקין.');
    expect(error.errors).toEqual({ phone: ['מספר טלפון לא תקין'] });
    expect(error.traceId).toBe('00-abc');
  });

  it('keeps the raw body for extensions such as the current state on 409', () => {
    const body = { title: 'עודכן על ידי משתמש אחר', current: { id: 7 } };
    const error = toApiError(new HttpErrorResponse({ status: 409, error: body }));

    expect(error.body).toEqual(body);
  });

  it('turns status 0 into a network error with a Hebrew message', () => {
    const error = toApiError(new HttpErrorResponse({ status: 0 }));

    expect(error.isNetworkError).toBe(true);
    expect(error.title).toContain('אין חיבור לשרת');
  });

  it('uses a generic message when the body is not ProblemDetails', () => {
    const error = toApiError(
      new HttpErrorResponse({ status: 502, error: '<html>Bad gateway</html>' }),
    );

    expect(error.status).toBe(502);
    expect(error.title).toBe('אירעה שגיאה. נסו שוב בעוד רגע.');
    expect(error.errors).toEqual({});
  });
});
