import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { tap } from 'rxjs';
import { Role, Session, Staff } from '../../shared/models/models';
import { Api } from '../services/api';

// The API enforces these rules. This copy only decides what the dashboard offers.
const ALLOWED = {
  orders: ['Owner', 'Manager', 'Finance', 'Kitchen', 'Support'],
  progress: ['Owner', 'Manager', 'Kitchen'],
  cancel: ['Owner', 'Manager', 'Support'],
  payments: ['Owner', 'Finance'],
  customers: ['Owner', 'Manager', 'Support'],
  menu: ['Owner', 'Manager', 'Kitchen'],
  menuEdit: ['Owner', 'Manager'],
  settings: ['Owner', 'Manager'],
  events: ['Owner', 'Manager'],
  reports: ['Owner', 'Manager', 'Finance'],
  owner: ['Owner'],
} satisfies Record<string, Role[]>;
export type Permission = keyof typeof ALLOWED;
const KEY = 'restaurant.session';

/** Holds the session token. Kept free of HttpClient so the interceptor can use it. */
@Injectable({ providedIn: 'root' })
export class SessionStore {
  readonly session = signal<Session | null>(this.restore());
  readonly staff = computed(() => this.session()?.staff ?? null);
  can(permission: Permission) { const allowed: Role[] = ALLOWED[permission]; return this.staff()?.roles.some(role => allowed.includes(role)) ?? false; }
  get active() { const session = this.session(); return session !== null && Date.parse(session.expiresAt) > Date.now(); }
  set(session: Session | null) {
    this.session.set(session);
    if (session) sessionStorage.setItem(KEY, JSON.stringify(session)); else sessionStorage.removeItem(KEY);
  }
  update(staff: Staff) { const session = this.session(); if (session) this.set({ ...session, staff }); }
  private restore(): Session | null {
    try {
      const saved = JSON.parse(sessionStorage.getItem(KEY) ?? 'null') as Session | null;
      return saved && typeof saved.token === 'string' && Array.isArray(saved.staff?.roles) && Date.parse(saved.expiresAt) > Date.now() ? saved : null;
    } catch { return null; }
  }
}

@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly api = inject(Api);
  private readonly store = inject(SessionStore);
  private readonly router = inject(Router);
  readonly staff = this.store.staff;
  can(permission: Permission) { return this.store.can(permission); }
  login(email: string, password: string) { return this.api.login(email, password).pipe(tap(session => this.store.set(session))); }
  /** Picks up role changes made since the last sign-in. */
  refresh() { this.api.me().subscribe({ next: staff => this.store.update(staff), error: () => undefined }); }
  /** True while the server is told about a sign-out, so the button can show it is working. */
  readonly leaving = signal(false);
  logout() {
    if (this.leaving()) return;
    this.leaving.set(true);
    // The device signs out even when the server cannot be reached; the session then ends on its own.
    this.api.logout().subscribe({ next: () => this.leave(), error: () => this.leave() });
  }
  leave() { this.leaving.set(false); this.store.set(null); void this.router.navigateByUrl('/login'); }
}
