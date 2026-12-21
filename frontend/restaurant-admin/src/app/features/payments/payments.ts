import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { Review } from '../../shared/models/models';
import { Pager } from '../../shared/components/pager';
import { Chip, State } from '../../shared/components/state';
import { LabelPipe, MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';
import { Reconciliation } from './reconciliation';
import { ReviewPanel } from './review-panel';
@Component({ selector: 'app-payments', imports: [RouterLink, State, Chip, Pager, ReviewPanel, Reconciliation, LabelPipe, MoneyPipe, WhenPipe], template: `
<div class="page-heading"><div><h1>Payment review</h1><p>A receipt photo is not proof of payment. Check the restaurant's own account first.</p></div></div>
<div class="tabs" role="group" aria-label="Payment lists">@for (tab of tabs; track tab[0]) {<button type="button" [class.active]="view() === tab[0]" [attr.aria-pressed]="view() === tab[0]" (click)="show(tab[0])">{{ tab[1] }}</button>}</div>
@if (notice(); as text) {<p class="notice" role="status">{{ text }}</p>}
@if (view() === 'reconciliation') {<app-reconciliation />} @else {
  <app-state [source]="reviews" [empty]="!reviews.data()?.items?.length" [heading]="view() === 'waiting' ? 'No payments to review' : 'No decisions yet'" text="Receipts customers send on WhatsApp appear here." />
  @if (reviews.data(); as page) { @if (page.items.length) {
    <ul class="review-list">@for (review of page.items; track review.id) {<li class="panel">
      <div class="row"><div><a class="link" [routerLink]="['/orders', review.orderId]">{{ review.orderNumber }}</a><strong>{{ review.amountMinor | money }} · {{ review.paymentMethod | label }}</strong><small>{{ review.customer }} · {{ review.paymentReference }} · {{ review.createdAt | when }}</small></div>
        @if (review.approved === null) {<button type="button" class="button primary" [attr.aria-expanded]="selected() === review.id" (click)="selected.set(selected() === review.id ? null : review.id)">{{ selected() === review.id ? 'Close' : 'Review' }}</button>}
        @else {<app-chip [value]="review.approved ? 'Verified' : 'Failed'" />}</div>
      @if (review.approved !== null) {<p class="muted">{{ review.approved ? 'Approved' : 'Rejected' }} by {{ review.reviewedBy }} · {{ review.reviewedAt | when }}@if (review.notes) { · {{ review.notes }}}</p>}
      @if (selected() === review.id) {<app-review-panel [review]="review" (decided)="decided($event)" />}</li>}</ul>
    <app-pager [page]="page.pageNumber" [size]="page.pageSize" [total]="page.total" (move)="go($event)" /> } } }` })
export class Payments {
  private readonly api = inject(Api);
  readonly tabs = [['waiting', 'Waiting'], ['decided', 'Decided'], ['reconciliation', 'Reconciliation']] as const;
  readonly view = signal<'waiting' | 'decided' | 'reconciliation'>('waiting');
  readonly page = signal(1); readonly selected = signal<string | null>(null); readonly notice = signal<string | null>(null);
  readonly reviews = new Live(() => this.api.reviews(this.page(), this.view() === 'decided'), 20_000);
  show(view: 'waiting' | 'decided' | 'reconciliation') { this.view.set(view); this.page.set(1); this.selected.set(null); this.notice.set(null); if (view !== 'reconciliation') this.reviews.reload(true); }
  go(page: number) { this.page.set(page); this.reviews.reload(); }
  decided(review: Review) { this.selected.set(null); this.notice.set(`${review.orderNumber}: payment ${review.approved ? 'approved' : 'rejected'}. The customer is being told.`); this.reviews.reload(); }
}
