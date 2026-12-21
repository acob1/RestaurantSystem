import { Component, computed, inject } from '@angular/core';
import { Observable, forkJoin, map, of, switchMap, tap } from 'rxjs';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Order, OrderStatus, OrderSummary } from '../../shared/models/models';
import { State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
import { nextStep } from '../orders/progress';

const COLUMNS: { status: OrderStatus; title: string }[] = [{ status: 'Paid', title: 'New' }, { status: 'Accepted', title: 'Accepted' }, { status: 'Preparing', title: 'Preparing' }, { status: 'Ready', title: 'Ready' }, { status: 'OutForDelivery', title: 'Out for delivery' }];
interface Ticket { summary: OrderSummary; order: Order; }
@Component({ selector: 'app-kitchen', imports: [State, WhenPipe], template: `
<div class="page-heading"><div><h1>Kitchen</h1><p>Only paid orders appear here, oldest first. Updates every 10 seconds.</p></div></div>
<app-state [source]="tickets" [empty]="!tickets.data()?.length" heading="No orders to cook" text="New paid orders appear here by themselves." />
@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
@if (tickets.data()?.length) {<div class="board">@for (column of board(); track column.status) {<section [attr.aria-label]="column.title"><h2>{{ column.title }} <span>{{ column.tickets.length }}</span></h2>
  @for (ticket of column.tickets; track ticket.summary.id) {<article class="ticket"><header><strong>{{ ticket.summary.orderNumber }}</strong><span>{{ ticket.summary.fulfillment }}</span></header>
    <ul>@for (item of ticket.order.items; track item.id) {<li><b>{{ item.quantity }} ×</b> {{ item.name }}@if (item.options) {<small>{{ item.options }}</small>}@if (item.instructions) {<em>“{{ item.instructions }}”</em>}</li>}</ul>
    @if (ticket.order.notes) {<p class="muted">{{ ticket.order.notes }}</p>}<small class="muted">Paid {{ ticket.order.paidAt | when }}</small>
    @if (step(ticket.summary); as next) {<button type="button" class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busyFor(ticket.summary.id) || null" [attr.aria-label]="next.text + ' ' + ticket.summary.orderNumber" (click)="move(ticket)">{{ next.text }}</button>}</article>}</section>}</div>}` })
export class Kitchen {
  private readonly api = inject(Api);
  private known = new Map<string, Order>();
  readonly step = nextStep;
  readonly action = new Action();
  readonly tickets = new Live(() => this.load(), 10_000);
  readonly board = computed(() => COLUMNS.map(column => ({ ...column, tickets: (this.tickets.data() ?? []).filter(x => x.summary.status === column.status) })));
  // Dishes never change after checkout, so each order's details are fetched once.
  private load(): Observable<Ticket[]> {
    return this.api.orders({ status: COLUMNS.map(x => x.status).join(','), pageSize: 100 }).pipe(switchMap(page => {
      const rows = page.items.map(summary => {
        const order = this.known.get(summary.id);
        return (order ? of(order) : this.api.order(summary.id)).pipe(map(found => ({ summary, order: found })));
      });
      return rows.length ? forkJoin(rows) : of([]);
    }), map(all => all.sort((a, b) => (a.order.paidAt ?? '').localeCompare(b.order.paidAt ?? ''))), tap(all => { this.known = new Map(all.map(x => [x.summary.id, x.order])); }));
  }
  move(ticket: Ticket) { const next = nextStep(ticket.summary); if (next) this.action.run(this.api.moveOrder(ticket.summary.id, next.to), () => this.tickets.reload(), ticket.summary.id); }
}
