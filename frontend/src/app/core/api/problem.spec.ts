import { describeDevice } from '../../shared/device';
import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { fieldError, toProblem } from './problem';

describe('toProblem', () => {
  it('reads code, detail, correlation ID and field errors of Problem Details', () => {
    const problem = toProblem(
      new HttpErrorResponse({
        status: 400,
        error: { code: 'validation_failed', detail: 'One or more fields are invalid.', correlationId: 'abc', errors: { email: ['Required.'], other: 'x' } },
      }),
    );
    expect(problem).toEqual({
      status: 400,
      code: 'validation_failed',
      message: 'One or more fields are invalid.',
      correlationId: 'abc',
      fieldErrors: { email: ['Required.'] },
    });
    expect(fieldError(problem, 'email')).toBe('Required.');
    expect(fieldError(problem, 'password')).toBeNull();
  });

  it('says the server cannot be reached for network failures', () => {
    expect(toProblem(new HttpErrorResponse({ status: 0 })).code).toBe('network');
  });

  it('turns Retry-After into words', () => {
    const problem = toProblem(new HttpErrorResponse({ status: 429, headers: new HttpHeaders({ 'Retry-After': '12' }), error: { code: 'rate_limited' } }));
    expect(problem.message).toBe('Too many attempts. Try again in 12 seconds.');
  });

  it('never shows server text of a 500 and keeps the reference from the header', () => {
    const problem = toProblem(
      new HttpErrorResponse({ status: 500, headers: new HttpHeaders({ 'X-Correlation-Id': 'ref-1' }), error: 'stack trace text' }),
    );
    expect(problem.message).not.toContain('stack');
    expect(problem.correlationId).toBe('ref-1');
  });

  it('handles errors that are not HTTP errors', () => {
    expect(toProblem(new Error('x')).code).toBe('client_error');
  });
});

describe('describeDevice', () => {
  it('names browser and system', () => {
    expect(describeDevice('Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/161.0 Safari/537.36')).toBe('Chrome on Windows');
    expect(describeDevice('Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15')).toBe('Safari on macOS');
    expect(describeDevice('Mozilla/5.0 (Windows NT 10.0) AppleWebKit/537.36 Chrome/120 Safari/537.36 Edg/120')).toBe('Edge on Windows');
    expect(describeDevice('curl/8.0')).toBe('curl/8.0');
    expect(describeDevice('')).toBe('Unknown device');
  });
});
