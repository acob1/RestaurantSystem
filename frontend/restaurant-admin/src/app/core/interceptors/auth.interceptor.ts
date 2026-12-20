import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { SessionStore } from '../auth/auth';
import { API_BASE } from '../services/api';

/** Sends the session token to the restaurant API only, and returns to sign-in when the session has ended. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const store = inject(SessionStore), router = inject(Router), root = `${inject(API_BASE)}/api/v1/`;
  const token = store.session()?.token;
  if (!request.url.startsWith(root) || request.url === `${root}auth/login` || !token) return next(request);
  return next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })).pipe(catchError((error: unknown) => {
    // A late answer to an old session must not end a newer one.
    if (error instanceof HttpErrorResponse && error.status === 401 && store.session()?.token === token) {
      store.set(null);
      void router.navigate(['/login'], { queryParams: { returnUrl: router.url, ended: true } });
    }
    return throwError(() => error);
  }));
};
