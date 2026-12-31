import { HttpErrorResponse } from '@angular/common/http';

/** An API error as the screens show it: RFC 9457 Problem Details reduced to what a user can act on. */
export interface ApiProblem {
  status: number;
  /** Stable code from the API, such as invalid_credentials. */
  code: string;
  message: string;
  /** Shown so that support can find the request in the logs. */
  correlationId: string | null;
  /** Messages per field, with the field names the client sent. */
  fieldErrors: Record<string, string[]>;
}

export function toProblem(error: unknown): ApiProblem {
  if (!(error instanceof HttpErrorResponse)) {
    return { status: 0, code: 'client_error', message: 'Something went wrong in the browser. Reload the page.', correlationId: null, fieldErrors: {} };
  }
  if (error.status === 0) {
    return { status: 0, code: 'network', message: 'The server cannot be reached. Check your connection and try again.', correlationId: null, fieldErrors: {} };
  }
  const body = typeof error.error === 'object' && error.error !== null ? (error.error as Record<string, unknown>) : {};
  const text = (name: string) => (typeof body[name] === 'string' ? (body[name] as string) : null);
  const fieldErrors: Record<string, string[]> = {};
  if (typeof body['errors'] === 'object' && body['errors'] !== null) {
    for (const [field, messages] of Object.entries(body['errors'] as Record<string, unknown>)) {
      if (Array.isArray(messages)) fieldErrors[field] = messages.filter((m): m is string => typeof m === 'string');
    }
  }
  const correlationId = text('correlationId') ?? error.headers?.get('X-Correlation-Id') ?? null;
  return { status: error.status, code: text('code') ?? 'request_failed', message: messageFor(error, text('detail')), correlationId, fieldErrors };
}

function messageFor(error: HttpErrorResponse, detail: string | null): string {
  if (error.status === 429) {
    const wait = Number(error.headers?.get('Retry-After'));
    return Number.isFinite(wait) && wait > 0 ? `Too many attempts. Try again in ${wait} seconds.` : 'Too many attempts. Try again shortly.';
  }
  if (error.status >= 500) return 'The server had a problem. Try again; if it keeps happening, give support the reference below.';
  return detail ?? 'The request could not be completed.';
}

/** Messages for one form field; the API names fields in camelCase. */
export function fieldError(problem: ApiProblem | null, field: string): string | null {
  return problem?.fieldErrors[field]?.join(' ') ?? null;
}
