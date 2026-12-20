import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Auth, Permission } from '../core/auth/auth';

const LINKS: { path: string; text: string; icon: string; needs: Permission }[] = [
  { path: '/', text: 'Overview', icon: '◫', needs: 'orders' }, { path: '/orders', text: 'Orders', icon: '☰', needs: 'orders' }, { path: '/kitchen', text: 'Kitchen', icon: '♨', needs: 'progress' },
  { path: '/payments', text: 'Payment review', icon: '₵', needs: 'payments' }, { path: '/handoffs', text: 'Waiting for staff', icon: '✆', needs: 'customers' },
  { path: '/customers', text: 'Customers', icon: '☺', needs: 'customers' }, { path: '/menu', text: 'Menu', icon: '▤', needs: 'menu' }, { path: '/reports', text: 'Reports', icon: '▦', needs: 'reports' },
  { path: '/events', text: 'Failed events', icon: '!', needs: 'events' }, { path: '/settings', text: 'Settings', icon: '⚙', needs: 'settings' },
  { path: '/staff', text: 'Staff', icon: '⚿', needs: 'owner' }, { path: '/activity', text: 'Audit log', icon: '≡', needs: 'owner' },
];
@Component({ selector: 'app-shell', imports: [RouterLink, RouterLinkActive, RouterOutlet], template: `
<a class="skip-link" href="#main-content" (click)="$event.preventDefault(); main.focus()">Skip to content</a>
<div class="workspace">
  <aside class="sidebar" [class.mobile-open]="navOpen()">
    <a class="brand" routerLink="/" (click)="navOpen.set(false)"><span class="brand-mark">ak<span>•</span></span><span>accra kitchen<small>RESTAURANT WORKSPACE</small></span></a>
    <nav aria-label="Main navigation">
      @for (link of links(); track link.path) {<a [routerLink]="link.path" routerLinkActive="active" [routerLinkActiveOptions]="{exact: link.path === '/'}" ariaCurrentWhenActive="page" (click)="navOpen.set(false)"><span aria-hidden="true">{{ link.icon }}</span> {{ link.text }}</a>}
    </nav>
    <div class="sidebar-bottom">@if (auth.staff(); as me) {<a routerLink="/account" (click)="navOpen.set(false)"><strong>{{ me.displayName }}</strong><small>{{ me.roles.join(', ') }}</small></a>}
      <button type="button" class="button secondary" (click)="auth.logout()">Sign out</button></div>
  </aside>
  @if (navOpen()) {<div class="backdrop" (click)="navOpen.set(false)"></div>}
  <div class="main-shell">
    <header class="topbar"><button type="button" class="mobile-toggle" aria-label="Toggle navigation" [attr.aria-expanded]="navOpen()" (click)="navOpen.set(!navOpen())">☰</button><span class="test-badge">Test environment · no real payments</span></header>
    <main id="main-content" #main tabindex="-1"><router-outlet /></main>
  </div>
</div>` })
export class Shell {
  readonly auth = inject(Auth);
  readonly navOpen = signal(false);
  readonly links = computed(() => LINKS.filter(link => this.auth.can(link.needs)));
  constructor() { this.auth.refresh(); }
}
