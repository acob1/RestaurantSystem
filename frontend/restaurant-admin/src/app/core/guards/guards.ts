import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Permission, SessionStore } from '../auth/auth';

export const signedIn: CanActivateFn = (_, state) => inject(SessionStore).active || inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
export const signedOut: CanActivateFn = () => !inject(SessionStore).active || inject(Router).createUrlTree(['/']);
export const allowed = (permission: Permission): CanActivateFn => () => inject(SessionStore).can(permission) || inject(Router).createUrlTree(['/no-access']);
