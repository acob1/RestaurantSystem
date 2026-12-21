import { Component, computed, inject, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Chip, FieldError, State } from '../../shared/components/state';
import { LabelPipe, MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';
import { Refund } from '../payments/refund';
import { cancellable, nextStep } from './progress';
@Component({ selector: 'app-order-detail', imports: [ReactiveFormsModule, RouterLink, State, Chip, FieldError, Refund, LabelPipe, MoneyPipe, WhenPipe], template: `
<a class="link back" routerLink="/orders">← All orders</a>
<app-state [source]="view" />
@if (view.data(); as data) { @let order = data.order;
  <div class="page-heading"><div><h1>{{ order.orderNumber }}</h1><p><app-chip [value]="order.status" /> {{ order.fulfillment | label }} · placed {{ order.createdAt | when }}</p></div>
    <div class="actions">@if (step(); as next) { @if (auth.can('progress')) {<button type="button" class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null" (click)="move()">{{ next.text }}</button>} }
      @if (canCancel() && !cancelling()) {<button type="button" class="button secondary" (click)="cancelling.set(true)">Cancel order</button>}</div></div>
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  @if (cancelling()) {<form class="panel form" (submit)="$event.preventDefault(); cancel()"><h2>Cancel this order?</h2>
    <p>The customer is told, with your reason. @if (order.paidAt) {<strong>This order is paid. Finance must refund it separately.</strong>}</p>
    <label>Reason<input [formControl]="reason" maxlength="300"></label><app-field-error [show]="reason.touched && reason.invalid" text="Give a reason." />
    <div class="actions"><button class="button danger" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Cancel order</button><button type="button" class="button secondary" (click)="cancelling.set(false)">Keep order</button></div></form>}
  <div class="columns"><section class="panel"><h2>Items</h2><div class="table-scroll"><table><thead><tr><th>Dish</th><th>Qty</th><th>Price</th><th>Total</th></tr></thead><tbody>
    @for (item of order.items; track item.id) {<tr><td><strong>{{ item.name }}</strong>@if (item.options) {<small>{{ item.options }}</small>}@if (item.instructions) {<small>“{{ item.instructions }}”</small>}</td><td>{{ item.quantity }}</td><td>{{ item.unitPriceMinor | money }}</td><td>{{ item.lineTotalMinor | money }}</td></tr>}</tbody></table></div>
    <dl class="totals"><div><dt>Subtotal</dt><dd>{{ order.subtotalMinor | money }}</dd></div>@if (order.discountMinor) {<div><dt>Discount @if (order.promotionName) {({{ order.promotionName }})}</dt><dd>−{{ order.discountMinor | money }}</dd></div>}@if (order.deliveryFeeMinor) {<div><dt>Delivery</dt><dd>{{ order.deliveryFeeMinor | money }}</dd></div>}<div class="grand"><dt>Total</dt><dd>{{ order.totalMinor | money }}</dd></div></dl></section>
  <div><section class="panel"><h2>Customer</h2><dl class="details">@if (order.deliveryAddress) {<div><dt>Deliver to</dt><dd>{{ order.deliveryAddress }}@if (order.deliveryLandmark) { ({{ order.deliveryLandmark }})}</dd></div>}@if (order.notes) {<div><dt>Notes</dt><dd>{{ order.notes }}</dd></div>}@if (!order.paidAt && order.paymentDueAt) {<div><dt>Pay before</dt><dd>{{ order.paymentDueAt | when }}</dd></div>}</dl>
    @if (auth.can('customers')) {<a class="link" [routerLink]="['/customers', order.customerId]">Open customer</a>}</section>
  <section class="panel"><h2>Payments</h2>@for (payment of data.payments; track payment.id) {<div class="row"><div><strong>{{ payment.method | label }} · {{ payment.amountMinor | money }}</strong><small>{{ payment.reference }}</small></div><app-chip [value]="payment.status" /></div>
    @if (payment.status === 'Verified' && auth.can('payments')) {<app-refund [paymentId]="payment.id" [online]="payment.method === 'Paystack'" [amountMinor]="payment.amountMinor" (done)="view.reload()" />}} @empty {<p class="muted">The customer has not chosen how to pay.</p>}</section>
  <section class="panel"><h2>History</h2><ul class="timeline">@for (change of data.history; track $index) {<li><app-chip [value]="change.to" /><small>{{ change.changedAt | when }}@if (change.changedBy) { · {{ change.changedBy }}}</small>@if (change.reason) {<p>{{ change.reason }}</p>}</li>}</ul></section></div></div>
}` })
export class OrderDetail {
  readonly id = input.required<string>();
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  readonly action = new Action();
  readonly cancelling = signal(false);
  readonly reason = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/\S/)] });
  readonly view = new Live(() => forkJoin({ order: this.api.order(this.id()), history: this.api.orderHistory(this.id()), payments: this.api.orderPayments(this.id()) }), 20_000, () => this.id());
  readonly step = computed(() => { const data = this.view.data(); return data && nextStep(data.order); });
  readonly canCancel = computed(() => { const data = this.view.data(); return !!data && this.auth.can('cancel') && cancellable(data.order.status); });
  move() { const next = this.step(); if (next) this.action.run(this.api.moveOrder(this.id(), next.to), () => this.view.reload()); }
  cancel() {
    this.reason.markAsTouched();
    if (this.reason.valid) this.action.run(this.api.cancelOrder(this.id(), this.reason.value.trim()), () => { this.cancelling.set(false); this.view.reload(); });
  }
}
