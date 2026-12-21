import { Component, inject } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Action } from '../../core/services/live';
import { FieldError } from '../../shared/components/state';
@Component({ selector: 'app-account', imports: [ReactiveFormsModule, FieldError], template: `
<div class="page-heading"><div><h1>Your account</h1><p>{{ auth.staff()?.email }} · {{ auth.staff()?.roles?.join(', ') }}</p></div></div>
<form class="panel form narrow" [formGroup]="form" (ngSubmit)="submit()" novalidate><h2>Change password</h2>
  <label>Current password<input type="password" formControlName="current" autocomplete="current-password"></label>
  <app-field-error [show]="form.controls.current.touched && form.controls.current.invalid" text="Enter your current password." />
  <label>New password<input type="password" formControlName="next" autocomplete="new-password"></label>
  <app-field-error [show]="form.controls.next.touched && form.controls.next.invalid" text="Use at least 12 characters." />
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  <p class="muted">You will be signed out everywhere and asked to sign in again.</p>
  <button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Change password</button></form>` })
export class Account {
  readonly auth = inject(Auth);
  private readonly api = inject(Api);
  readonly action = new Action();
  readonly form = inject(NonNullableFormBuilder).group({ current: ['', Validators.required], next: ['', [Validators.required, Validators.minLength(12)]] });
  submit() {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const { current, next } = this.form.getRawValue();
    this.action.run(this.api.changePassword(current, next), () => this.auth.leave());
  }
}
