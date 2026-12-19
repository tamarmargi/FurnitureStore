import { HttpErrorResponse } from '@angular/common/http';

/** A failed API call, normalised from the server's ProblemDetails (or from a network failure). */
export class ApiError extends Error {
  constructor(
    /** HTTP status; 0 when the server could not be reached. */
    readonly status: number,
    /** Hebrew message from the server, or a generic one. */
    readonly title: string,
    readonly detail: string | null,
    /** Validation errors per field (400 from ValidationProblemDetails). */
    readonly errors: Readonly<Record<string, readonly string[]>>,
    readonly traceId: string | null,
    /** The raw response body, for ProblemDetails extensions such as `current` on 409. */
    readonly body: unknown,
  ) {
    super(title);
    this.name = 'ApiError';
  }

  /** האם השרת לא היה זמין כלל (סטטוס 0, למשל אין אינטרנט או timeout). */
  get isNetworkError(): boolean {
    return this.status === 0;
  }
}

const NETWORK_MESSAGE = 'אין חיבור לשרת. בדקו את החיבור לאינטרנט ונסו שוב.';
const GENERIC_MESSAGE = 'אירעה שגיאה. נסו שוב בעוד רגע.';

interface ProblemDetailsBody {
  title?: unknown;
  detail?: unknown;
  errors?: unknown;
  traceId?: unknown;
}

/** ממיר שגיאת HTTP ל-ApiError אחיד: כותרת בעברית, שגיאות לפי שדה, traceId וגוף התשובה המקורי. */
export function toApiError(response: HttpErrorResponse): ApiError {
  if (response.status === 0) {
    return new ApiError(0, NETWORK_MESSAGE, null, {}, null, null);
  }
  const body: ProblemDetailsBody =
    typeof response.error === 'object' && response.error !== null ? response.error : {};
  return new ApiError(
    response.status,
    typeof body.title === 'string' && body.title ? body.title : GENERIC_MESSAGE,
    typeof body.detail === 'string' ? body.detail : null,
    readErrors(body.errors),
    typeof body.traceId === 'string' ? body.traceId : null,
    response.error ?? null,
  );
}

/** מחלץ מ-ValidationProblemDetails רק שדות שהערך שלהם רשימת הודעות טקסט, ומדלג על כל השאר. */
function readErrors(value: unknown): Record<string, string[]> {
  if (typeof value !== 'object' || value === null) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(value)) {
    if (Array.isArray(messages)) {
      result[field] = messages.filter((m): m is string => typeof m === 'string');
    }
  }
  return result;
}
