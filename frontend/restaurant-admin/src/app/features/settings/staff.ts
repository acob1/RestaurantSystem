import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { ROLES, Role, Staff } from '../../shared/models/models';
import { Chip, FieldError, State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
const HELP: Record<Role, string> = { Owner: 'everything, including staff and payment accounts', Manager: 'orders, menu, customers, settings, reports', Finance: 'payment review, refunds, reports', Kitchen: 'kitchen board and dish availability', Support: 'customers, chats, cancelling orders' };
@Component({ selector: 'app-staff', imports: [ReactiveFormsModule, State, Chip, FieldError, WhenPipe], template: `
<div class="page-heading"><div><h1>Staff</h1><p>Changing a role, password or status signs that person out.</p></div></div>
<div class="columns"><section class="panel"><h2>Accounts</h2><app-state [source]="staff" />@for (person of staff.data() ?? []; track person.id) {<div class="row"><div><strong>{{ person.displayName }}</strong><small>{{ person.email }} · {{ person.roles.join(', ') }} · last sign-in {{ person.lastLoginAt | when }}</small></div><div class="actions"><app-chip [value]="person.active ? 'Active' : 'Deactivated'" /><button type="button" class="button secondary" [attr.aria-label]="'Edit ' + person.displayName" (click)="edit(person)">Edit</button></div></div>}</section>
<form class="panel form" [formGroup]="form" (ngSubmit)="save()" novalidate><h2>{{ editing() ? 'Edit account' : 'New account' }}</h2>
  <label>Name<input formControlName="displayName" maxlength="100" autocomplete="off"></label><app-field-error [show]="bad('displayName')" text="Enter a name." /><label>Email<input type="email" formControlName="email" maxlength="254" autocomplete="off"></label><app-field-error [show]="bad('email')" text="Enter a valid email address." />
  <label>{{ editing() ? 'New password (leave empty to keep)' : 'First password' }}<input type="password" formControlName="password" maxlength="200" autocomplete="new-password"></label><app-field-error [show]="passwordBad()" text="Use at least 12 characters." />
  <fieldset><legend>Roles</legend>@for (role of roles; track role) {<label class="check"><input type="checkbox" [checked]="chosen().includes(role)" (change)="toggle(role)"> <span><strong>{{ role }}</strong>: {{ help[role] }}</span></label>}</fieldset><app-field-error [show]="noRole()" text="Choose at least one role." />
  @if (editing()) {<label class="check"><input type="checkbox" formControlName="active"> Account is active</label>}@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (message(); as text) {<p class="notice" role="status">{{ text }}</p>}
  <div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save account</button>@if (editing()) {<button type="button" class="button secondary" (click)="reset()">Cancel</button>}</div></form></div>` })
export class StaffPage {
  private readonly api = inject(Api);
  readonly roles = ROLES; readonly help = HELP;
  readonly staff = new Live(() => this.api.staff()); readonly action = new Action();
  readonly editing = signal<string | null>(null); readonly chosen = signal<Role[]>([]); readonly message = signal<string | null>(null); readonly noRole = signal(false); readonly passwordBad = signal(false);
  readonly form = inject(NonNullableFormBuilder).group({ displayName: ['', [Validators.required, Validators.pattern(/\S/)]], email: ['', [Validators.required, Validators.email]], password: '', active: true });
  bad(name: 'displayName' | 'email') { const control = this.form.controls[name]; return control.touched && control.invalid; }
  toggle(role: Role) { this.chosen.update(all => all.includes(role) ? all.filter(x => x !== role) : [...all, role]); }
  edit(person: Staff) { this.reset(); this.editing.set(person.id); this.form.setValue({ displayName: person.displayName, email: person.email, password: '', active: person.active }); this.form.controls.email.disable(); this.chosen.set([...person.roles]); }
  reset() { this.editing.set(null); this.message.set(null); this.noRole.set(false); this.passwordBad.set(false); this.action.error.set(null); this.form.reset(); this.form.controls.email.enable(); this.chosen.set([]); }
  save() {
    this.form.markAllAsTouched(); this.message.set(null);
    const { displayName, email, password, active } = this.form.getRawValue(), id = this.editing(), roles = this.chosen();
    this.noRole.set(!roles.length); this.passwordBad.set(password.length < 12 && !(id && !password));
    if (this.form.invalid || this.noRole() || this.passwordBad()) return;
    this.action.run(id ? this.api.updateStaff(id, { displayName: displayName.trim(), roles, active, newPassword: password || null }) : this.api.createStaff({ email: email.trim(), displayName: displayName.trim(), password, roles }), person => { this.reset(); this.message.set(`${person.displayName} saved.`); this.staff.reload(); });
  }
}
