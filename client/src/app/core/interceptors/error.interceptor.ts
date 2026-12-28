import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { NavigationExtras, Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { SnackbarService } from '../services/snackbar.service';

/** For requests that deal with their errors themselves, so the customer doesn't see a message. */
export const HANDLES_ERRORS = new HttpContextToken(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.context.get(HANDLES_ERRORS)) return next(req);

  const router = inject(Router);
  const snackbar = inject(SnackbarService);
  
  const message = (err: HttpErrorResponse, fallback: string) =>
    err.error?.title || err.error?.message || (typeof err.error === 'string' && err.error) || fallback;

  return next(req).pipe(
    catchError((err: HttpErrorResponse) => {
      if (err.status === 400) {
        if (err.error?.errors) {
          const modelStateErrors = [];
          for (const key in err.error.errors) {
            if (err.error.errors[key]) {
              modelStateErrors.push(err.error.errors[key])
            }
          }
          throw modelStateErrors.flat();
        } else {
          snackbar.error(message(err, 'Something went wrong'));
        }
      }
      if (err.status === 401) {
        snackbar.error(message(err, 'Please log in'));
      }
      if (err.status === 403) {
        snackbar.error('Forbidden');
      }
      if (err.status === 404) {
        router.navigateByUrl('/not-found');
      }
      if (err.status === 409) {
        snackbar.error(message(err, 'Please reload and try again'));
      }
      if (err.status === 429) {
        snackbar.error('Too many requests, please wait a minute and try again');
      }
      if (err.status === 500) {
        const navigationExtras: NavigationExtras = {state: {error: err.error}}
        router.navigateByUrl('/server-error', navigationExtras);
      }
      return throwError(() => err)
    })
  )
};
