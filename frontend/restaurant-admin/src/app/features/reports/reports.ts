import { Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { ReportDay } from '../../shared/models/models';
import { Trend } from '../../shared/components/trend';
import { State } from '../../shared/components/state';
import { MoneyPipe, accraDay } from '../../shared/pipes/pipes';
@Component({ selector: 'app-reports', imports: [ReactiveFormsModule, RouterLink, State, Trend, MoneyPipe], template: `
<div class="page-heading"><div><h1>Reports</h1><p>Revenue counts verified payments only.</p></div></div>
<form class="toolbar panel" [formGroup]="range" (ngSubmit)="show()"><label>From<input type="date" formControlName="from"></label><label>To<input type="date" formControlName="to"></label><button class="button primary" [disabled]="report.loading()" [attr.aria-busy]="report.loading() || null">Show report</button></form>
@if (problem(); as text) {<p class="notice warning" role="alert">{{ text }}</p>}<app-state [source]="report" />
@if (report.data(); as r) { @if (r.testPayments) {<p class="notice">These figures include test and simulated payments. They are not real income.</p>}
  <div class="cards many"><div class="card"><span>Orders</span><strong>{{ total().orders }}</strong></div><div class="card"><span>Completed</span><strong>{{ total().completed }}</strong></div><div class="card"><span>Verified payments</span><strong>{{ total().paymentsVerified }}</strong></div><div class="card"><span>Failed payments</span><strong>{{ total().paymentsFailed }}</strong></div><div class="card"><span>Revenue</span><strong class="sum">{{ total().revenueMinor | money }}</strong></div><div class="card"><span>Refunded</span><strong class="sum">{{ total().refundedMinor | money }}</strong></div></div>
  @if (r.pendingReconciliation) {<div class="notice warning"><p><strong>{{ r.pendingReconciliation }} payment {{ r.pendingReconciliation === 1 ? 'issue needs' : 'issues need' }} reconciling.</strong></p>@if (auth.can('payments')) {<a class="button secondary" routerLink="/payments">Open payments</a>}</div>}
  @if (r.days.length > 1) {<section class="panel"><h2>Revenue trend (GHS)</h2><app-trend [days]="r.days" /></section>}
  <section class="panel"><h2>By day</h2><div class="table-scroll"><table><thead><tr><th>Day</th><th>Orders</th><th>Completed</th><th>Cancelled</th><th>Paid</th><th>Failed</th><th>Revenue</th><th>Refunded</th></tr></thead><tbody>@for (day of r.days; track day.day) {<tr><td>{{ day.day }}</td><td>{{ day.orders }}</td><td>{{ day.completed }}</td><td>{{ day.cancelled }}</td><td>{{ day.paymentsVerified }}</td><td>{{ day.paymentsFailed }}</td><td>{{ day.revenueMinor | money }}</td><td>{{ day.refundedMinor | money }}</td></tr>}</tbody></table></div></section>
  <section class="panel"><h2>Best sellers</h2>@if (r.topItems.length) {<div class="table-scroll"><table><thead><tr><th>Dish</th><th>Sold</th><th>Value</th></tr></thead><tbody>@for (item of r.topItems; track item.name) {<tr><td>{{ item.name }}</td><td>{{ item.quantity }}</td><td>{{ item.totalMinor | money }}</td></tr>}</tbody></table></div>} @else {<p class="muted">No paid orders in this period.</p>}</section>}` })
export class Reports {
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  readonly range = inject(NonNullableFormBuilder).group({ from: accraDay(-6), to: accraDay() }); readonly problem = signal<string | null>(null);
  readonly report = new Live(() => { const { from, to } = this.range.getRawValue(); return this.api.report(from, to); });
  readonly total = computed(() => { const sum = (key: Exclude<keyof ReportDay, 'day'>) => (this.report.data()?.days ?? []).reduce((all, day) => all + day[key], 0);
    return { orders: sum('orders'), completed: sum('completed'), paymentsVerified: sum('paymentsVerified'), paymentsFailed: sum('paymentsFailed'), revenueMinor: sum('revenueMinor'), refundedMinor: sum('refundedMinor') }; });
  show() { const { from, to } = this.range.getRawValue(); this.problem.set(!from || !to || from > to ? 'Choose a first day that is not after the last day.' : null); if (!this.problem()) this.report.reload(); }
}
