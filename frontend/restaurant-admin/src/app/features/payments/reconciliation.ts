import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Chip, FieldError, State } from '../../shared/components/state';
import { LabelPipe, MoneyPipe, WhenPipe } from '../../shared/pipes/pipes';
import { Refund } from './refund';
@Component({ selector: 'app-reconciliation', imports: [ReactiveFormsModule, State, Chip, FieldError, Refund, LabelPipe, MoneyPipe, WhenPipe], template: `
<app-state [source]="items" [empty]="!items.data()?.length" heading="Everything matches" text="Payments that do not fit their order, and refunds that are due, appear here." />
<ul class="review-list">@for (item of items.data() ?? []; track item.paymentAttemptId + item.kind + item.transactionId) {<li class="panel">
  <div class="row"><div><strong>{{ item.orderNumber }} · {{ item.amountMinor | money }}</strong><small>{{ item.method | label }} · {{ item.paymentReference }} · order {{ item.orderStatus | label }} · {{ item.since | when }}</small></div><app-chip [value]="item.kind" /></div><p>{{ item.detail }}</p>
  @if (item.kind === 'Mismatch' && item.transactionId; as id) { @if (closing() === id) {<form class="form" (submit)="$event.preventDefault(); resolve(id)"><label>What did you do about it?<input [formControl]="note" maxlength="500"></label><app-field-error [show]="note.touched && note.invalid" text="Write a short note for the record." />
      @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}<div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save and close</button><button type="button" class="button secondary" (click)="closing.set(null)">Back</button></div></form>}
    @else {<button type="button" class="button secondary" (click)="start(id)">Close with a note…</button>} }
  @else if (item.kind !== 'Mismatch') {<app-refund [paymentId]="item.paymentAttemptId" [online]="item.method === 'Paystack'" [amountMinor]="item.amountMinor" (done)="items.reload()" />}</li>}</ul>` })
export class Reconciliation {
  private readonly api = inject(Api);
  readonly items = new Live(() => this.api.reconciliation(), 30_000);
  readonly action = new Action(); readonly closing = signal<string | null>(null);
  readonly note = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/\S/)] });
  start(id: string) { this.note.reset(); this.action.error.set(null); this.closing.set(id); }
  resolve(id: string) { this.note.markAsTouched(); if (this.note.valid) this.action.run(this.api.resolveMismatch(id, this.note.value.trim()), () => { this.closing.set(null); this.items.reload(); }); }
}
