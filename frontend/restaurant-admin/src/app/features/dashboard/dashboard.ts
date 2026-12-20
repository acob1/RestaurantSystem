import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { Chip, State } from '../../shared/components/state';
import { MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';
@Component({ selector: 'app-dashboard', imports: [RouterLink, State, Chip, MoneyPipe, WhenPipe], template: `
<div class="page-heading"><div><h1>Overview</h1><p>Today at the restaurant. Updates every 20 seconds.</p></div><button type="button" class="button secondary" (click)="overview.reload()" [disabled]="overview.loading()">Refresh</button></div>
<app-state [source]="overview" />
@if (overview.data(); as o) {
  <div class="cards">
    <a class="card" routerLink="/orders"><span>Orders today</span><strong>{{ o.ordersToday }}</strong></a>
    <a class="card" routerLink="/orders" [queryParams]="{status: 'AwaitingConfirmation,AwaitingPayment'}"><span>Awaiting payment</span><strong>{{ o.awaitingPayment }}</strong></a>
    <a class="card" [routerLink]="auth.can('payments') ? '/payments' : '/orders'" [queryParams]="auth.can('payments') ? {} : {status: 'PaymentUnderReview'}"><span>Payments under review</span><strong>{{ o.paymentsUnderReview }}</strong></a>
    <a class="card" [routerLink]="auth.can('progress') ? '/kitchen' : '/orders'" [queryParams]="auth.can('progress') ? {} : {status: 'Paid,Accepted,Preparing,Ready'}"><span>In the kitchen</span><strong>{{ o.inKitchen }}</strong></a>
    <a class="card" routerLink="/orders" [queryParams]="{status: 'Completed'}"><span>Completed today</span><strong>{{ o.completedToday }}</strong></a>
    @if (o.revenueTodayMinor !== null) {<div class="card"><span>Verified revenue today (test)</span><strong>{{ o.revenueTodayMinor | money }}</strong></div>}
  </div>
  @if (o.handoffsWaiting && auth.can('customers')) {<div class="notice warning"><p><strong>{{ o.handoffsWaiting }} {{ o.handoffsWaiting === 1 ? 'customer is' : 'customers are' }} waiting for a person.</strong></p><a class="button secondary" routerLink="/handoffs">Open chats</a></div>}
  @if (o.needsAttention && auth.can('events')) {<div class="notice warning"><p><strong>{{ o.needsAttention }} {{ o.needsAttention === 1 ? 'event needs' : 'events need' }} a decision.</strong> A message or payment notification did not complete.</p><a class="button secondary" routerLink="/events">Review</a></div>}
  <section class="panel"><h2>Recent activity</h2>
    @if (o.recent.length) {<ul class="timeline">@for (change of o.recent; track $index) {<li><a [routerLink]="['/orders', change.orderId]">{{ change.orderNumber }}</a> <app-chip [value]="change.to" /><small>{{ change.at | when }}@if (change.changedBy) { · {{ change.changedBy }}}</small></li>}</ul>}
    @else {<div class="empty"><p>Order changes will appear here.</p></div>}
  </section>
}` })
export class Dashboard {
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  readonly overview = new Live(() => this.api.overview(), 20_000);
}
