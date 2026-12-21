import { Component, inject, input } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { Auth } from '../../core/auth/auth';
import { Action } from '../../core/services/live';
import { FieldError } from '../../shared/components/state';
@Component({ selector: 'app-login', imports: [ReactiveFormsModule, FieldError], template: `
<main class="login"><form class="panel form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
  <span class="brand"><span class="brand-mark">ak<span>•</span></span><span>accra kitchen<small>Restaurant workspace</small></span></span>
  <h1>Sign in</h1>
  @if (ended() && !action.error()) {<p class="notice" role="status">Your session ended. Sign in to continue.</p>}
  <label>Email<input type="email" formControlName="email" autocomplete="username" [attr.aria-invalid]="bad('email')"></label>
  <app-field-error [show]="bad('email')" text="Enter your email address." />
  <label>Password<input type="password" formControlName="password" autocomplete="current-password" [attr.aria-invalid]="bad('password')"></label>
  <app-field-error [show]="bad('password')" text="Enter your password." />
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  <button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">{{ action.busy() ? 'Signing in…' : 'Sign in' }}</button>
  <p class="muted">Accounts are created by the restaurant owner.</p>
</form></main>` })
export class Login {
  readonly returnUrl = input<string>();
  readonly ended = input<string>();
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);
  readonly action = new Action();
  readonly form = inject(NonNullableFormBuilder).group({ email: ['', [Validators.required, Validators.email]], password: ['', Validators.required] });
  bad(name: 'email' | 'password') { const control = this.form.controls[name]; return control.invalid && control.touched; }
  submit() {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const { email, password } = this.form.getRawValue();
    this.action.run(this.auth.login(email.trim(), password), () => {
      const target = this.returnUrl();
      void this.router.navigateByUrl(target && /^\/(?![/\\])/.test(target) && !target.startsWith('/login') ? target : '/');
    });
  }
}
