import { Type } from '@angular/core';
import { provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Routes, provideRouter, withComponentInputBinding } from '@angular/router';
import { SessionStore } from './core/auth/auth';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { API_BASE } from './core/services/api';
import { Order, Review, Role, Session } from './shared/models/models';

export const API = 'https://api.example.com/api/v1';
export const session = (...roles: Role[]): Session => ({ token: 'session-token', expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
  staff: { id: 's1', email: 'ama@example.test', displayName: 'Ama', roles, active: true, lastLoginAt: null } });

/** Real services, guards and interceptor against a controlled HTTP backend. */
export function configure(roles: Role[] = [], routes: Routes = []) {
  sessionStorage.clear();
  TestBed.configureTestingModule({ providers: [provideHttpClient(withXhr(), withInterceptors([authInterceptor])), provideHttpClientTesting(), provideRouter(routes, withComponentInputBinding()), { provide: API_BASE, useValue: 'https://api.example.com' }] });
  if (roles.length) TestBed.inject(SessionStore).set(session(...roles));
  return TestBed.inject(HttpTestingController);
}
export async function render<T>(type: Type<T>, inputs: Record<string, unknown> = {}) {
  const fixture = TestBed.createComponent(type);
  for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
  fixture.detectChanges();
  const element = fixture.nativeElement as HTMLElement;
  const button = (text: string) => [...element.querySelectorAll('button')].find(x => (x.getAttribute('aria-label') ?? x.textContent ?? '').trim().startsWith(text));
  return {
    fixture, page: fixture.componentInstance, element, button, text: () => element.textContent ?? '',
    update: () => { fixture.detectChanges(); },
    click: (text: string) => { const found = button(text); if (!found) throw new Error(`No button "${text}"`); found.click(); fixture.detectChanges(); },
    type: (selector: string, value: string) => { const field = element.querySelector<HTMLInputElement>(selector)!; field.value = value; field.dispatchEvent(new Event('input')); fixture.detectChanges(); },
  };
}
export const page = <T>(items: T[]) => ({ items, pageNumber: 1, pageSize: 20, total: items.length });
export const order = (more: Partial<Order> = {}): Order => ({ id: 'o1', customerId: 'c1', orderNumber: 'RST-20261220-0001', status: 'Paid', fulfillment: 'Pickup', deliveryAddress: null, deliveryLandmark: null, subtotalMinor: 11000, deliveryFeeMinor: 0,
  discountMinor: 0, totalMinor: 11000, items: [{ id: 'i1', menuItemId: 'm1', name: 'Jollof', unitPriceMinor: 5500, quantity: 2, instructions: 'Extra pepper', lineTotalMinor: 11000, options: null }], createdAt: '2026-12-20T10:00:00Z',
  paymentDueAt: null, paidAt: '2026-12-20T10:05:00Z', completedAt: null, notes: null, promotionName: null, ...more });
export const review = (more: Partial<Review> = {}): Review => ({ id: 'r1', paymentAttemptId: 'p1', paymentReference: 'PAY-1', orderId: 'o1', orderNumber: 'RST-20261220-0001', orderStatus: 'PaymentUnderReview', customer: 'Kojo', amountMinor: 11000, currency: 'GHS',
  paymentMethod: 'MoMo', paymentStatus: 'Processing', approved: null, reviewedBy: null, notes: null, createdAt: '2026-12-20T10:00:00Z', reviewedAt: null,
  receipts: [{ id: 'e1', uploadedAt: '2026-12-20T10:00:00Z', format: 'png', bytes: 100, duplicateImage: false, deleted: false, candidateReference: null, candidateAmountMinor: null }], ...more });
