import { Injectable, InjectionToken, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import * as m from '../../shared/models/models';

export const API_BASE = new InjectionToken<string>('API_BASE');
type Query = Record<string, string | number | boolean>;
const filled = (query: Record<string, string | number | boolean | null | undefined>): Query =>
  Object.fromEntries(Object.entries(query).filter((x): x is [string, string | number | boolean] => x[1] !== null && x[1] !== undefined && x[1] !== ''));

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE);
  private readonly root = `${this.base}/api/v1`;
  private get<T>(path: string, params: Query = {}) { return this.http.get<T>(this.root + path, { params }); }
  private post<T>(path: string, body: unknown = {}) { return this.http.post<T>(this.root + path, body); }
  private put<T>(path: string, body: unknown) { return this.http.put<T>(this.root + path, body); }
  private patch<T>(path: string, body: unknown) { return this.http.patch<T>(this.root + path, body); }
  private remove<T = void>(path: string) { return this.http.delete<T>(this.root + path); }

  ready() { return this.http.get(`${this.base}/health/ready`, { responseType: 'text' }); }
  restaurant() { return this.get<m.RestaurantProfile>('/restaurant'); }

  login(email: string, password: string) { return this.post<m.Session>('/auth/login', { email, password }); }
  logout() { return this.post<void>('/auth/logout'); }
  me() { return this.get<m.Staff>('/auth/me'); }
  changePassword(currentPassword: string, newPassword: string) { return this.post<void>('/auth/password', { currentPassword, newPassword }); }
  staff() { return this.get<m.Staff[]>('/staff'); }
  createStaff(body: { email: string; displayName: string; password: string; roles: m.Role[] }) { return this.post<m.Staff>('/staff', body); }
  updateStaff(id: string, body: { displayName: string; roles: m.Role[]; active: boolean; newPassword: string | null }) { return this.put<m.Staff>(`/staff/${id}`, body); }
  audit(page: number, resourceId = '') { return this.get<m.Page<m.AuditEntry>>('/audit', filled({ page, pageSize: 50, resourceId })); }

  overview() { return this.get<m.Overview>('/overview'); }
  report(from: string, to: string) { return this.get<m.Report>('/reports', { from, to }); }
  events() { return this.get<m.EventIssue[]>('/internal/events'); }
  retryEvent(id: string) { return this.post<void>(`/internal/events/${id}/retry`); }

  categories() { return this.get<m.Category[]>('/menu/categories'); }
  saveCategory(id: string | null, body: { name: string; sortOrder: number }) { return id ? this.put<m.Category>(`/menu/categories/${id}`, body) : this.post<m.Category>('/menu/categories', body); }
  deleteCategory(id: string) { return this.remove(`/menu/categories/${id}`); }
  menu(page = 1) { return this.get<m.Page<m.MenuItem>>('/menu/manage/items', { page, pageSize: 100 }); }
  saveItem(id: string | null, body: m.SaveMenuItem) { return id ? this.put<m.MenuItem>(`/menu/items/${id}`, body) : this.post<m.MenuItem>('/menu/items', body); }
  deleteItem(id: string) { return this.remove(`/menu/items/${id}`); }
  setAvailability(id: string, available: boolean) { return this.patch<m.MenuItem>(`/menu/items/${id}/availability`, { available }); }
  uploadImage(id: string, file: File) {
    const body = new FormData();
    body.append('file', file);
    return this.http.put<m.MenuItem>(`${this.root}/menu/items/${id}/image`, body, { reportProgress: true, observe: 'events' });
  }
  removeImage(id: string) { return this.remove<m.MenuItem>(`/menu/items/${id}/image`); }
  promotions() { return this.get<m.Promotion[]>('/menu/promotions'); }
  savePromotion(id: string | null, body: m.SavePromotion) { return id ? this.put<m.Promotion>(`/menu/promotions/${id}`, body) : this.post<m.Promotion>('/menu/promotions', body); }
  deletePromotion(id: string) { return this.remove(`/menu/promotions/${id}`); }

  orders(query: { page?: number; pageSize?: number; status?: string; search?: string }) { return this.get<m.Page<m.OrderSummary>>('/orders', filled(query)); }
  order(id: string) { return this.get<m.Order>(`/orders/${id}`); }
  orderHistory(id: string) { return this.get<m.OrderChange[]>(`/orders/${id}/history`); }
  orderPayments(id: string) { return this.get<m.Payment[]>(`/orders/${id}/payments`); }
  moveOrder(id: string, status: m.OrderStatus) { return this.patch<m.Order>(`/orders/${id}/status`, { status }); }
  cancelOrder(id: string, reason: string) { return this.post<m.Order>(`/orders/${id}/cancel`, { reason }); }

  reviews(page: number, decided: boolean) { return this.get<m.Page<m.Review>>('/payments/reviews', { page, pageSize: 20, decided }); }
  decide(id: string, body: m.Decision) { return this.post<m.Review>(`/payments/reviews/${id}/decision`, body); }
  receiptAccess(id: string) { return this.get<{ url: string; expiresAt: string }>(`/payments/evidence/${id}/access`); }
  deleteReceipt(id: string) { return this.remove(`/payments/evidence/${id}`); }
  transactions(paymentId: string) { return this.get<m.Transaction[]>(`/payments/${paymentId}/transactions`); }
  refund(paymentId: string, body: m.RefundRequest) { return this.post<m.Payment>(`/payments/${paymentId}/refund`, body); }
  reconciliation() { return this.get<m.ReconciliationItem[]>('/payments/reconciliation'); }
  resolveMismatch(transactionId: string, note: string) { return this.post<void>(`/payments/reconciliation/${transactionId}/resolve`, { note }); }

  customers(page: number, search: string) { return this.get<m.Page<m.Customer>>('/customers', filled({ page, pageSize: 20, search })); }
  customer(id: string) { return this.get<m.Customer>(`/customers/${id}`); }
  updateCustomer(id: string, body: { name: string | null; phone: string | null }) { return this.patch<m.Customer>(`/customers/${id}`, body); }
  customerOrders(id: string) { return this.get<m.OrderSummary[]>(`/customers/${id}/orders`); }
  conversation(customerId: string) { return this.get<m.Conversation>(`/customers/${customerId}/conversation`); }
  messages(sessionId: string) { return this.get<m.Message[]>(`/conversations/session/${sessionId}/messages`, { limit: 100 }); }
  handoffs() { return this.get<m.Handoff[]>('/conversations/handoffs'); }
  handOff(sessionId: string, reason: string) { return this.post<m.Conversation>(`/conversations/session/${sessionId}/handoff`, { reason }); }
  reply(sessionId: string, text: string) { return this.post<m.Message>(`/conversations/session/${sessionId}/reply`, { text }); }
  resolveHandoff(sessionId: string) { return this.post<m.Conversation>(`/conversations/session/${sessionId}/resolve`); }

  settings() { return this.get<m.Settings>('/settings'); }
  saveSettings(body: m.SaveSettings) { return this.put<m.Settings>('/settings', body); }
  savePaymentDetails(body: m.PaymentDetails) { return this.put<m.Settings>('/settings/payment-details', body); }
}
