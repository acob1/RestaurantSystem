import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin, map } from 'rxjs';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { ReportDay } from '../../shared/models/models';
import { Icon } from '../../shared/components/icon';
import { Chip, State } from '../../shared/components/state';
import { Trend } from '../../shared/components/trend';
import { InitialsPipe, MoneyPipe, WhenPipe, accraDay } from '../../shared/pipes/pipes';

const sum = (days: ReportDay[]) => days.reduce((all, day) => all + day.revenueMinor, 0);
@Component({ selector: 'app-dashboard', imports: [RouterLink, State, Chip, Icon, Trend, InitialsPipe, MoneyPipe, WhenPipe], template: `
<div class="page-heading"><div><h1><span class="sr-only">Overview: </span>{{ greeting }}</h1><p>{{ today }} · updates every 20 seconds</p></div><button type="button" class="button secondary" (click)="refresh()" [disabled]="overview.loading()" [attr.aria-busy]="overview.loading() || null"><app-icon name="refresh" /> Refresh</button></div>
<app-state [source]="overview" />
@if (overview.data(); as o) {
  <div class="cards">
    @if (o.revenueTodayMinor !== null) {<div class="card"><span>Verified revenue today<app-icon class="tint green" name="coins" /></span><strong class="sum">{{ o.revenueTodayMinor | money }}</strong><small>Test and simulated payments</small></div>}
    <a class="card" routerLink="/orders"><span>Orders today<app-icon class="tint orange" name="bag" /></span><strong>{{ o.ordersToday }}</strong><small>{{ o.completedToday }} completed today</small></a>
    <a class="card" [routerLink]="auth.can('progress') ? '/kitchen' : '/orders'" [queryParams]="auth.can('progress') ? {} : {status: 'Paid,Accepted,Preparing,Ready'}"><span>In the kitchen<app-icon class="tint blue" name="flame" /></span><strong>{{ o.inKitchen }}</strong><small>Paid and not yet completed</small></a>
    <a class="card" routerLink="/orders" [queryParams]="{status: 'AwaitingConfirmation,AwaitingPayment'}"><span>Awaiting payment<app-icon class="tint red" name="clock" /></span><strong>{{ o.awaitingPayment }}</strong><small>Waiting for the customer to pay</small></a>
  </div>
  <div class="dash"><div>
    @if (trends) {<section class="panel" [class.stale]="trends.loading() && trends.data()"><header class="panel-head"><span class="badge-icon"><app-icon name="chart" /></span><h2>Revenue trends</h2>
        <div class="segments" role="group" aria-label="Period">@for (days of [7, 30]; track days) {<button type="button" [class.active]="period() === days" [attr.aria-pressed]="period() === days" (click)="show(days)">{{ days }} days</button>}</div></header>
      <app-state [source]="trends" />
      @if (trends.data(); as t) {<p class="figure"><strong>{{ t.total | money }}</strong>@if (t.change !== null) {<span class="delta" [class.down]="t.change < 0">{{ t.change < 0 ? '−' : '+' }}{{ t.change < 0 ? -t.change : t.change }}%</span>}<span class="muted">{{ t.before | money }} in the {{ t.length }} days before</span></p>
        <app-trend [days]="t.days" [previous]="t.previous" /><a class="link" routerLink="/reports">See the daily table</a>}</section>}
    <section class="panel"><header class="panel-head"><span class="badge-icon"><app-icon name="bag" /></span><h2>Recent orders</h2><a class="button secondary" routerLink="/orders">All orders</a></header>
      <app-state [source]="orders" [empty]="!orders.data()?.items?.length" heading="No orders yet" text="Orders placed on WhatsApp appear here." />
      @if (orders.data()?.items?.length) {<div class="table-scroll"><table><thead><tr><th>Order</th><th>Customer</th><th>Status</th><th class="number">Amount</th></tr></thead><tbody>
        @for (order of orders.data()!.items; track order.id) {<tr><td><a [routerLink]="['/orders', order.id]">{{ order.orderNumber }}</a><small>{{ order.createdAt | when }}</small></td><td><span class="person"><span class="avatar" aria-hidden="true">{{ order.customer | initials }}</span>{{ order.customer }}</span></td><td><app-chip [value]="order.status" /></td><td class="number"><strong>{{ order.totalMinor | money }}</strong></td></tr>}</tbody></table></div>}</section>
  </div><div>
    @if (trends?.data(); as t) {<section class="insight"><p><span class="badge-icon"><app-icon name="star" /></span>Best seller · last {{ t.length }} days</p>
      <h2>@if (t.top[0]; as best) {{{ best.name }} leads with {{ best.quantity }} sold} @else {Your best seller will show here after the first paid order}</h2></section>}
    <section class="panel urgent"><header class="panel-head"><span class="badge-icon"><app-icon name="alert" /></span><h2>Needs attention</h2>@if (tasks().length) {<span class="chip bad">{{ tasks().length }} open</span>}</header>
      <ul class="tasks">@for (task of tasks(); track task.link) {<li><a [routerLink]="task.link" [queryParams]="task.query"><app-icon class="tint box" [class]="task.tint" [name]="task.icon" /><span><strong>{{ task.title }}</strong><small>{{ task.text }}</small></span></a></li>} @empty {<li class="muted">All clear. Nothing is waiting for you.</li>}</ul></section>
    @if (trends?.data(); as t) { @if (t.top.length) {<section class="panel"><header class="panel-head"><span class="badge-icon"><app-icon name="menu" /></span><h2>Top dishes</h2><span class="muted">Sold in {{ t.length }} days</span></header>
      <ul class="ranks">@for (dish of t.top; track dish.name) {<li><span>{{ dish.name }}</span><b>{{ dish.quantity }}</b><div class="meter"><div [style.width.%]="dish.quantity / t.top[0].quantity * 100"></div></div></li>}</ul></section>} }
    <section class="panel"><header class="panel-head"><span class="badge-icon"><app-icon name="clock" /></span><h2>Recent activity</h2></header>
      @if (o.recent.length) {<ul class="timeline">@for (change of o.recent.slice(0, 6); track $index) {<li><a [routerLink]="['/orders', change.orderId]">{{ change.orderNumber }}</a> <app-chip [value]="change.to" /><small>{{ change.at | when }}@if (change.changedBy) { · {{ change.changedBy }}}</small></li>}</ul>}
      @else {<p class="muted">Order changes will appear here.</p>}</section>
  </div></div>
}` })
export class Dashboard {
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  readonly overview = new Live(() => this.api.overview(), 20_000);
  readonly orders = new Live(() => this.api.orders({ page: 1, pageSize: 6 }), 20_000);
  readonly period = signal(7);
  readonly trends = this.auth.can('reports') ? new Live(() => this.compare(this.period()), 120_000) : null;
  readonly today = new Intl.DateTimeFormat('en-GB', { timeZone: 'Africa/Accra', weekday: 'long', day: 'numeric', month: 'long' }).format(new Date());
  readonly greeting = (() => { const hour = new Date().getUTCHours(); return `Good ${hour < 12 ? 'morning' : hour < 17 ? 'afternoon' : 'evening'}, ${this.auth.staff()?.displayName.split(' ')[0] ?? ''}`; })(); // Accra is UTC all year.
  readonly tasks = computed(() => {
    const o = this.overview.data(), review = this.auth.can('payments');
    if (!o) return [];
    return [
      { count: o.paymentsUnderReview, allowed: true, icon: 'receipt' as const, tint: 'orange', link: review ? '/payments' : '/orders', query: review ? {} : { status: 'PaymentUnderReview' },
        title: `${o.paymentsUnderReview} ${o.paymentsUnderReview === 1 ? 'payment' : 'payments'} to review`, text: review ? 'Check the money arrived, then decide' : 'Waiting for Finance' },
      { count: o.handoffsWaiting, allowed: this.auth.can('customers'), icon: 'chat' as const, tint: 'blue', link: '/handoffs', query: {},
        title: `${o.handoffsWaiting} ${o.handoffsWaiting === 1 ? 'customer is' : 'customers are'} waiting for a person`, text: 'The assistant stays silent until you answer' },
      { count: o.needsAttention, allowed: this.auth.can('events'), icon: 'alert' as const, tint: 'red', link: '/events', query: {},
        title: `${o.needsAttention} ${o.needsAttention === 1 ? 'event needs' : 'events need'} a decision`, text: 'A message or payment notice did not complete' },
    ].filter(x => x.allowed && x.count);
  });
  private compare(length: number) {
    return forkJoin([this.api.report(accraDay(1 - length), accraDay()), this.api.report(accraDay(1 - 2 * length), accraDay(-length))]).pipe(map(([now, earlier]) => {
      const total = sum(now.days), before = sum(earlier.days);
      return { length, days: now.days, previous: earlier.days, total, before, change: before ? Math.round((total - before) / before * 100) : null, top: now.topItems.slice(0, 5) };
    }));
  }
  show(days: number) { this.period.set(days); this.trends?.reload(); }
  refresh() { this.overview.reload(); this.orders.reload(); this.trends?.reload(); }
}
