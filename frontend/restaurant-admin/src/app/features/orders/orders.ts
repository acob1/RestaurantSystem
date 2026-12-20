import { Component, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { Pager } from '../../shared/components/pager';
import { Chip, State } from '../../shared/components/state';
import { LabelPipe, MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';

const FILTERS = [['', 'All orders'], ['AwaitingConfirmation,AwaitingPayment', 'Awaiting payment'], ['PaymentUnderReview', 'Payment under review'], ['Paid,Accepted,Preparing,Ready', 'In the kitchen'],
  ['OutForDelivery', 'Out for delivery'], ['Completed', 'Completed'], ['Cancelled,Expired', 'Cancelled or expired'], ['Refunded', 'Refunded']] as const;
@Component({ selector: 'app-orders', imports: [ReactiveFormsModule, RouterLink, State, Chip, Pager, LabelPipe, MoneyPipe, WhenPipe], template: `
<div class="page-heading"><div><h1>Orders</h1><p>Customers order through WhatsApp. Updates every 20 seconds.</p></div></div>
<section class="panel"><form class="toolbar" [formGroup]="filters">
  <label>Search<input type="search" formControlName="search" placeholder="Order number, name or phone"></label>
  <label>Status<select formControlName="status">@for (option of options; track option[0]) {<option [value]="option[0]">{{ option[1] }}</option>}</select></label></form>
<app-state [source]="orders" [empty]="!orders.data()?.items?.length" heading="No orders found" text="Try another search or status." />
@if (orders.data(); as page) { @if (page.items.length) {
  <div class="table-scroll"><table><thead><tr><th>Order</th><th>Customer</th><th>Status</th><th>Type</th><th>Items</th><th>Total</th><th>Placed</th></tr></thead>
  <tbody>@for (order of page.items; track order.id) {<tr><td><a class="link" [routerLink]="['/orders', order.id]">{{ order.orderNumber }}</a></td><td>{{ order.customer }}</td><td><app-chip [value]="order.status" /></td><td>{{ order.fulfillment | label }}</td><td>{{ order.itemCount }}</td><td class="nowrap">{{ order.totalMinor | money }}</td><td class="nowrap">{{ order.createdAt | when }}</td></tr>}</tbody></table></div>
  <app-pager [page]="page.pageNumber" [size]="page.pageSize" [total]="page.total" (move)="go($event)" /> } }
</section>` })
export class Orders {
  readonly status = input<string>();
  readonly search = input<string>();
  readonly options = FILTERS;
  private readonly api = inject(Api);
  readonly page = signal(1);
  readonly filters = new FormGroup({ search: new FormControl('', { nonNullable: true }), status: new FormControl('', { nonNullable: true }) });
  readonly orders = new Live(() => this.api.orders({ page: this.page(), pageSize: 20, ...this.filters.getRawValue() }), 20_000);
  constructor() {
    effect(() => { const status = this.status(); if (status && FILTERS.some(x => x[0] === status)) this.filters.controls.status.setValue(status); });
    effect(() => { const search = this.search(); if (search !== undefined) this.filters.setValue({ search, status: '' }); });
    this.filters.valueChanges.pipe(debounceTime(300), takeUntilDestroyed()).subscribe(() => this.go(1));
  }
  go(page: number) { this.page.set(page); this.orders.reload(); }
}
