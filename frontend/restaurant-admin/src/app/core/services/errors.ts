import { HttpErrorResponse } from '@angular/common/http';

/** Turns a failed request into something a person can act on. */
export function explain(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong. Try again.';
  const body = error.error as { error?: unknown; detail?: unknown; errors?: Record<string, string[]> } | null;
  if (error.status === 0) return 'The server could not be reached. Free hosting can take a minute to wake up; try again shortly.';
  if (error.status === 403) return 'Your role does not allow this.';
  if (error.status === 429) return 'Too many attempts. Wait a minute and try again.';
  if (error.status >= 500) return 'The server had a problem. Try again in a moment.';
  if (typeof body?.error === 'string') return body.error;
  const invalid = body?.errors && Object.values(body.errors).flat()[0];
  if (invalid) return invalid;
  if (typeof body?.detail === 'string') return body.detail;
  return error.status === 404 ? 'This record was not found.' : 'The request was not accepted. Check the details and try again.';
}
