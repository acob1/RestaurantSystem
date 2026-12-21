import { Component, effect, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Settings } from '../../shared/models/models';
import { FieldError, State } from '../../shared/components/state';
import { fromMinor, toMinor } from '../../shared/pipes/pipes';
@Component({ selector: 'app-settings', imports: [ReactiveFormsModule, State, FieldError], template: `
<div class="page-heading"><div><h1>Settings</h1>@if (settings.data(); as s) {<p>The restaurant is {{ s.openNow ? 'open' : 'closed' }} for orders now.</p>}</div></div><app-state [source]="settings" />
@if (settings.data()) {<form class="panel form" [formGroup]="form" (ngSubmit)="save()" novalidate><h2>Restaurant</h2>
  <div class="pair"><label>Name<input formControlName="restaurantName" maxlength="100"></label><label>Pickup address<input formControlName="pickupAddress" maxlength="300"></label></div>
  <div class="pair"><label>Delivery fee (GHS)<input formControlName="deliveryFee" inputmode="decimal"></label><label>Time to pay (minutes)<input type="number" min="1" formControlName="paymentWindowMinutes"></label></div>
  <label class="check"><input type="checkbox" formControlName="deliveryEnabled"> Delivery available</label><label class="check"><input type="checkbox" formControlName="orderingPaused"> Pause new orders</label>
  <fieldset formArrayName="hours"><legend>Opening hours</legend><p class="muted">Accra time. The same opening and closing time means open all day. A closing time before the opening time runs past midnight.</p>
    @for (day of form.controls.hours.controls; track $index) {<div class="option" [formGroup]="day"><strong>{{ day.controls.day.value }}</strong><label>Opens<input type="time" formControlName="opens"></label><label>Closes<input type="time" formControlName="closes"></label><label class="check"><input type="checkbox" formControlName="closed"> Closed</label></div>}</fieldset>
  <app-field-error [show]="invalid()" text="Fill in the name, pickup address, delivery fee, payment time and opening hours." />@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (saved()) {<p class="notice" role="status">Settings saved.</p>}
  <div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save settings</button></div></form>
  @if (auth.can('owner')) {<form class="panel form" [formGroup]="payment" (ngSubmit)="savePayment()" novalidate><h2>Manual payment details</h2><p class="notice warning">Test mode: use made-up accounts. Customers are told not to send real money.</p>
    <div class="pair"><label>Mobile Money number<input formControlName="moMoNumber" maxlength="40"></label><label>Mobile Money name<input formControlName="moMoName" maxlength="100"></label></div><div class="pair"><label>Bank<input formControlName="bankName" maxlength="100"></label><label>Account number<input formControlName="bankAccountNumber" maxlength="40"></label><label>Account name<input formControlName="bankAccountName" maxlength="100"></label></div>
    @if (paymentAction.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (paymentSaved()) {<p class="notice" role="status">Payment details saved.</p>}<div class="actions"><button class="button primary" [disabled]="paymentAction.busy()" [attr.aria-busy]="paymentAction.busy() || null">Save payment details</button></div></form>}
  <section class="panel"><h2>Connections</h2><p class="muted">WhatsApp, Paystack, Cloudinary and AI keys are set on the server and never shown here. Live payments are blocked.</p></section>}` })
export class SettingsPage {
  readonly auth = inject(Auth);
  private readonly api = inject(Api); private readonly build = inject(NonNullableFormBuilder);
  readonly settings = new Live(() => this.api.settings()); readonly action = new Action(); readonly paymentAction = new Action();
  readonly saved = signal(false); readonly paymentSaved = signal(false); readonly invalid = signal(false);
  readonly form = this.build.group({ restaurantName: ['', Validators.required], pickupAddress: ['', Validators.required], deliveryFee: ['', Validators.required], paymentWindowMinutes: [60, [Validators.required, Validators.min(1)]], deliveryEnabled: true, orderingPaused: false, hours: this.build.array([this.day('', '', '', false)]) });
  readonly payment = this.build.group({ bankName: '', bankAccountNumber: '', bankAccountName: '', moMoNumber: '', moMoName: '' });
  constructor() { effect(() => { const settings = this.settings.data(); if (settings) this.fill(settings); }); }
  private day(day: string, opens: string, closes: string, closed: boolean) { return this.build.group({ day, opens: [opens, Validators.required], closes: [closes, Validators.required], closed }); }
  private fill(s: Settings) {
    this.form.controls.hours.clear();
    for (const x of s.openingHours) this.form.controls.hours.push(this.day(x.day, x.opens, x.closes, x.closed));
    this.form.patchValue({ restaurantName: s.restaurantName, pickupAddress: s.pickupAddress, deliveryFee: fromMinor(s.deliveryFeeMinor), paymentWindowMinutes: s.paymentWindowMinutes, deliveryEnabled: s.deliveryEnabled, orderingPaused: s.orderingPaused });
    if (this.payment.pristine) this.payment.setValue({ ...s.paymentDetails });
  }
  save() {
    const { hours, deliveryFee, ...rest } = this.form.getRawValue(), fee = toMinor(deliveryFee);
    this.saved.set(false); this.invalid.set(this.form.invalid || fee === null);
    if (this.form.invalid || fee === null) return;
    this.action.run(this.api.saveSettings({ ...rest, deliveryFeeMinor: fee, openingHours: hours }), settings => { this.settings.data.set(settings); this.saved.set(true); });
  }
  savePayment() { this.paymentSaved.set(false); this.paymentAction.run(this.api.savePaymentDetails(this.payment.getRawValue()), () => { this.payment.markAsPristine(); this.paymentSaved.set(true); }); }
}
