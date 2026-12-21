import { Component, inject, input, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action } from '../../core/services/live';
import { Decision, Review } from '../../shared/models/models';
import { MoneyPipe, WhenPipe, toMinor } from '../../shared/pipes/pipes';
@Component({ selector: 'app-review-panel', imports: [ReactiveFormsModule, MoneyPipe, WhenPipe], template: `
<div class="columns inset"><section><h3>1. Look at the receipt</h3>
  @for (receipt of review().receipts; track receipt.id) {<div class="receipt"><p>{{ receipt.uploadedAt | when }} · {{ receipt.format }}</p>
    @if (receipt.duplicateImage) {<p class="notice warning" role="alert"><strong>Same photo used before.</strong> This exact image was already sent for another payment.</p>}
    @if (receipt.candidateReference || receipt.candidateAmountMinor) {<p class="muted">Read from photo, unconfirmed: {{ receipt.candidateReference }} {{ receipt.candidateAmountMinor | money }}</p>}
    @if (receipt.deleted) {<p class="muted">The photo was deleted.</p>} @else if (images()[receipt.id]; as url) {<img [src]="url" alt="Payment receipt sent by the customer" referrerpolicy="no-referrer" (error)="expired(receipt.id)">}
    @else {<button type="button" class="button secondary" [disabled]="viewing.busy()" [attr.aria-busy]="viewing.busy() || null" (click)="view(receipt.id)">View receipt</button>}</div>} @empty {<p class="muted">No receipt photo was sent.</p>}
  @if (viewing.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}</section>
<section><h3>2. Check the money arrived</h3><p>Expected: <strong>{{ review().amountMinor | money }}</strong></p>
  <form class="form" [formGroup]="form" (ngSubmit)="ask('approve')" novalidate>
    <label class="check"><input type="checkbox" formControlName="simulated"> Simulated approval (test mode, no real payment)</label>
    @if (!form.controls.simulated.value) {<label>Transaction reference in the restaurant's account<input formControlName="reference" maxlength="100" autocomplete="off"></label>
      <label>Amount received (GHS)<input formControlName="amount" inputmode="decimal" autocomplete="off"></label>}
    <label>Note <span class="muted">(needed to reject; the customer sees it)</span><textarea formControlName="notes" rows="2" maxlength="500"></textarea></label>
    @if (problem(); as text) {<small class="field-error" role="alert">{{ text }}</small>}
    @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
    @if (asking(); as choice) {<div class="notice" role="alertdialog" aria-label="Confirm decision"><p>{{ choice === 'approve' ? (form.controls.simulated.value ? 'Approve as a simulated payment?' : 'Approve? You confirm you saw this money in the restaurant account.') : 'Reject this payment and tell the customer why?' }}</p>
      <div class="actions"><button type="button" class="button" [class.primary]="choice === 'approve'" [class.danger]="choice === 'reject'" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null" (click)="confirm()">{{ choice === 'approve' ? 'Confirm approval' : 'Confirm rejection' }}</button><button type="button" class="button secondary" (click)="asking.set(null)">Back</button></div></div>}
    @else {<div class="actions"><button class="button primary">Approve</button><button type="button" class="button secondary" (click)="ask('reject')">Reject</button></div>}</form></section></div>` })
export class ReviewPanel {
  readonly review = input.required<Review>();
  readonly decided = output<Review>();
  private readonly api = inject(Api);
  readonly action = new Action(); readonly viewing = new Action();
  readonly images = signal<Record<string, string>>({});
  readonly asking = signal<'approve' | 'reject' | null>(null); readonly problem = signal<string | null>(null);
  readonly form = inject(NonNullableFormBuilder).group({ simulated: false, reference: '', amount: '', notes: '' });
  /** The link lasts only minutes and is kept in memory, never stored. */
  view(id: string) { this.viewing.run(this.api.receiptAccess(id), access => this.images.update(all => ({ ...all, [id]: access.url }))); }
  expired(id: string) { this.images.update(all => Object.fromEntries(Object.entries(all).filter(x => x[0] !== id))); this.viewing.error.set('The receipt link expired or could not be opened. View it again.'); }
  ask(choice: 'approve' | 'reject') {
    const { simulated, reference, amount, notes } = this.form.getRawValue();
    this.problem.set(choice === 'reject' ? (notes.trim() ? null : 'Say why the payment is rejected.')
      : simulated ? null : !reference.trim() ? 'Enter the transaction reference from the restaurant account.' : toMinor(amount) !== this.review().amountMinor ? 'The amount received must match the order total exactly.' : null);
    this.asking.set(this.problem() ? null : choice);
  }
  confirm() {
    const choice = this.asking();
    if (!choice) return;
    // Read again: fields may have changed since the first click.
    this.ask(choice);
    if (!this.asking()) return;
    const { simulated, reference, amount, notes } = this.form.getRawValue(), approved = choice === 'approve', real = approved && !simulated;
    const body: Decision = { approved, notes: notes.trim() || null, transactionReference: real ? reference.trim() : null, receivedAmountMinor: real ? toMinor(amount) : null, simulated: approved && simulated };
    this.action.run(this.api.decide(this.review().id, body), review => this.decided.emit(review));
  }
}
