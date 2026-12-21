import { Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Auth, Permission } from '../core/auth/auth';
import { Api } from '../core/services/api';
import { Live } from '../core/services/live';
import { Icon, IconName } from '../shared/components/icon';
import { InitialsPipe } from '../shared/pipes/pipes';

type Count = 'inKitchen' | 'paymentsUnderReview' | 'handoffsWaiting' | 'needsAttention';
interface Link { path: string; text: string; icon: IconName; needs: Permission; count?: Count; }
const GROUPS: { title: string; links: Link[] }[] = [
  { title: 'Today', links: [{ path: '/', text: 'Overview', icon: 'grid', needs: 'orders' }] },
  { title: 'Sell', links: [{ path: '/orders', text: 'Orders', icon: 'bag', needs: 'orders' }, { path: '/kitchen', text: 'Kitchen', icon: 'flame', needs: 'progress', count: 'inKitchen' }, { path: '/menu', text: 'Menu', icon: 'menu', needs: 'menu' }] },
  { title: 'Customers', links: [{ path: '/handoffs', text: 'Waiting for staff', icon: 'chat', needs: 'customers', count: 'handoffsWaiting' }, { path: '/customers', text: 'Customers', icon: 'people', needs: 'customers' }] },
  { title: 'Finance', links: [{ path: '/payments', text: 'Payment review', icon: 'receipt', needs: 'payments', count: 'paymentsUnderReview' }, { path: '/reports', text: 'Reports', icon: 'chart', needs: 'reports' }] },
  { title: 'Manage', links: [{ path: '/settings', text: 'Settings', icon: 'gear', needs: 'settings' }, { path: '/staff', text: 'Staff', icon: 'key', needs: 'owner' },
    { path: '/events', text: 'Failed events', icon: 'alert', needs: 'events', count: 'needsAttention' }, { path: '/activity', text: 'Audit log', icon: 'list', needs: 'owner' }] },
];
@Component({ selector: 'app-shell', imports: [RouterLink, RouterLinkActive, RouterOutlet, Icon, InitialsPipe], host: { '(document:keydown)': 'shortcut($event)' }, template: `
<a class="skip-link" href="#main-content" (click)="$event.preventDefault(); main.focus()">Skip to content</a>
<div class="workspace">
  <aside class="sidebar" [class.mobile-open]="navOpen()">
    <a class="brand" routerLink="/" (click)="navOpen.set(false)"><span class="brand-mark">ak<span>•</span></span><span>accra kitchen<small>Restaurant workspace</small></span></a>
    <nav aria-label="Main navigation">
      @for (group of groups(); track group.title) {<p class="nav-title">{{ group.title }}</p>
        @for (link of group.links; track link.path) {@let waiting = count(link);<a [routerLink]="link.path" routerLinkActive="active" [routerLinkActiveOptions]="{exact: link.path === '/'}" ariaCurrentWhenActive="page" [attr.aria-description]="waiting ? waiting + ' waiting' : null" (click)="navOpen.set(false)"><app-icon [name]="link.icon" /> {{ link.text }}@if (waiting) {<b class="count" aria-hidden="true">{{ waiting }}</b>}</a>}}
    </nav>
    <div class="sidebar-bottom">@if (auth.staff(); as me) {<a class="me" routerLink="/account" (click)="navOpen.set(false)"><span class="avatar" aria-hidden="true">{{ me.displayName | initials }}</span><span><strong>{{ me.displayName }}</strong><small>{{ me.roles.join(', ') }}</small></span></a>}
      <button type="button" class="icon-button" aria-label="Sign out" title="Sign out" [disabled]="auth.leaving()" [attr.aria-busy]="auth.leaving() || null" (click)="auth.logout()"><app-icon name="exit" /></button></div>
  </aside>
  @if (navOpen()) {<div class="backdrop" (click)="navOpen.set(false)"></div>}
  <div class="main-shell">
    <header class="topbar"><button type="button" class="icon-button mobile-toggle" aria-label="Toggle navigation" [attr.aria-expanded]="navOpen()" (click)="navOpen.set(!navOpen())"><app-icon name="bars" /></button>
      <form class="quick-search" role="search" (submit)="$event.preventDefault(); find(box.value); box.blur()"><app-icon name="search" /><input #box type="search" aria-label="Find an order" placeholder="Search orders, names, phones…"><kbd aria-hidden="true">{{ keys }}</kbd></form>
      <span class="test-badge">Test mode<span> · no real payments</span></span>
      @if (auth.can('progress')) {<a class="button primary kitchen-link" routerLink="/kitchen">Open kitchen <app-icon name="flame" /></a>}</header>
    <main id="main-content" #main tabindex="-1"><router-outlet /></main>
  </div>
</div>` })
export class Shell {
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');
  readonly navOpen = signal(false);
  readonly keys = /Mac|iPhone|iPad/.test(navigator.userAgent) ? '⌘ K' : 'Ctrl K';
  readonly groups = computed(() => GROUPS.map(group => ({ ...group, links: group.links.filter(link => this.auth.can(link.needs)) })).filter(group => group.links.length));
  private readonly waiting = new Live(() => this.api.overview(), 30_000);
  constructor() { this.auth.refresh(); }
  count(link: Link) { return link.count ? this.waiting.data()?.[link.count] ?? 0 : 0; }
  find(text: string) { void this.router.navigate(['/orders'], { queryParams: { search: text.trim() } }); }
  shortcut(event: KeyboardEvent) { if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') { event.preventDefault(); this.box().nativeElement.focus(); } }
}
