import { ApplicationConfig, inject, provideAppInitializer } from '@angular/core';
import { provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { API_BASE } from './core/services/api';
import { RuntimeConfig } from './core/services/runtime-config';
import { routes } from './app.routes';
export const appConfig: ApplicationConfig = {
  providers: [
    // XHR, because the fetch backend cannot report upload progress.
    provideHttpClient(withXhr(), withInterceptors([authInterceptor])), provideRouter(routes, withComponentInputBinding()), RuntimeConfig,
    provideAppInitializer(() => inject(RuntimeConfig).load()),
    { provide: API_BASE, useFactory: () => inject(RuntimeConfig).apiBaseUrl }]
};
