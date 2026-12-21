import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of, throwError } from 'rxjs';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Customer } from '../../shared/models/models';
import { Chip, State } from '../../shared/components/state';
import { MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';
import { Chat } from './chat';
@Component({ selector: 'app-customer-detail', imports: [ReactiveFormsModule, RouterLink, State, Chip, Chat, MoneyPipe, WhenPipe], template: `
<a class="link back" routerLink="/customers">← All customers</a><app-state [source]="view" />
@if (view.data(); as data) { @let customer = data.customer;
  <div class="page-heading"><div><h1>{{ customer.name || 'Unnamed customer' }}</h1><p>{{ customer.whatsAppId }} · last active {{ customer.lastActiveAt | when }}</p></div>@if (!editing()) {<button type="button" class="button secondary" (click)="edit(customer)">Edit</button>}</div>
  @if (editing()) {<form class="panel form narrow" [formGroup]="form" (ngSubmit)="save()"><label>Name<input formControlName="name" maxlength="100"></label><label>Phone<input formControlName="phone" maxlength="20" inputmode="tel"></label>
    @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}<div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save</button><button type="button" class="button secondary" (click)="editing.set(false)">Cancel</button></div></form>}
  <div class="columns"><section class="panel"><h2>Orders</h2>@for (order of data.orders; track order.id) {<div class="row"><div><a class="link" [routerLink]="['/orders', order.id]">{{ order.orderNumber }}</a><small>{{ order.createdAt | when }} · {{ order.totalMinor | money }}</small></div><app-chip [value]="order.status" /></div>} @empty {<p class="muted">No orders yet.</p>}</section>
  <section class="panel"><h2>Conversation</h2>@if (data.conversation; as chat) {<app-chat [sessionId]="chat.id" [withStaff]="chat.state === 'HandedOff'" (changed)="view.reload()" />} @else {<p class="muted">No conversation yet.</p>}</section></div>
}` })
export class CustomerDetail {
  readonly id = input.required<string>();
  private readonly api = inject(Api);
  readonly action = new Action(); readonly editing = signal(false);
  readonly form = inject(NonNullableFormBuilder).group({ name: '', phone: '' });
  readonly view = new Live(() => forkJoin({ customer: this.api.customer(this.id()), orders: this.api.customerOrders(this.id()),
    conversation: this.api.conversation(this.id()).pipe(catchError((error: unknown) => error instanceof HttpErrorResponse && error.status === 404 ? of(null) : throwError(() => error))) }), 0, () => this.id());
  edit(customer: Customer) { this.form.setValue({ name: customer.name ?? '', phone: customer.phone ?? '' }); this.editing.set(true); }
  save() { const { name, phone } = this.form.getRawValue(); this.action.run(this.api.updateCustomer(this.id(), { name: name.trim() || null, phone: phone.trim() || null }), () => { this.editing.set(false); this.view.reload(); }); }
}
