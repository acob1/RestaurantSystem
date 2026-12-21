import { Component, inject, input, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action } from '../../core/services/live';
import { FieldError } from '../../shared/components/state';
import { MoneyPipe } from '../../shared/pipes/pipes';
@Component({ selector: 'app-refund', imports: [ReactiveFormsModule, FieldError, MoneyPipe], template: `
@if (!open()) {<button type="button" class="button secondary" (click)="open.set(true)">Refund…</button>} @else {
<form class="form inset" [formGroup]="form" (ngSubmit)="submit()" novalidate><h3>Refund {{ amountMinor() | money }}</h3>
  <label>Reason<input formControlName="reason" maxlength="300"></label><app-field-error [show]="form.controls.reason.touched && form.controls.reason.invalid" text="Give a reason." />
  @if (online()) {<p class="muted">Paystack sends the money back to the customer. This is test mode, so no real money moves.</p>}
  @else {<label class="check"><input type="checkbox" formControlName="simulated"> Simulated refund (test mode, no money was sent)</label>
    @if (!form.controls.simulated.value) {<label>Transaction reference of the money you sent back<input formControlName="reference" maxlength="100"></label>}}
  @if (missing()) {<small class="field-error" role="alert">Enter the transaction reference, or mark this as simulated.</small>}
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  <div class="actions"><button class="button danger" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Confirm refund</button><button type="button" class="button secondary" (click)="open.set(false)">Close</button></div></form>}` })
export class Refund {
  readonly paymentId = input.required<string>(); readonly online = input.required<boolean>(); readonly amountMinor = input.required<number>();
  readonly done = output<void>();
  private readonly api = inject(Api);
  readonly action = new Action(); readonly open = signal(false); readonly missing = signal(false);
  readonly form = inject(NonNullableFormBuilder).group({ reason: ['', [Validators.required, Validators.pattern(/\S/)]], reference: '', simulated: false });
  submit() {
    this.form.markAllAsTouched();
    const { reason, reference, simulated } = this.form.getRawValue();
    this.missing.set(!this.online() && !simulated && !reference.trim());
    if (this.form.invalid || this.missing()) return;
    const manual = !this.online();
    this.action.run(this.api.refund(this.paymentId(), { reason: reason.trim(), transactionReference: manual && !simulated ? reference.trim() : null, simulated: manual && simulated }), () => { this.open.set(false); this.done.emit(); });
  }
}
