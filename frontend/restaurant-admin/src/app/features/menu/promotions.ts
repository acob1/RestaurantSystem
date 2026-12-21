import { Component, inject, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Promotion } from '../../shared/models/models';
import { FieldError, State } from '../../shared/components/state';
import { MoneyPipe, WhenPipe, accraDay, fromMinor, toMinor } from '../../shared/pipes/pipes';
const inOrder = (group: AbstractControl) => { const { from, until } = group.value as { from: string; until: string }; return from && until && from <= until ? null : { dates: true }; };
@Component({ selector: 'app-promotions', imports: [ReactiveFormsModule, State, FieldError, MoneyPipe, WhenPipe], template: `
<div class="columns"><section class="panel"><h2>Promotions</h2><p class="muted">The best matching promotion is applied at checkout.</p><app-state [source]="promotions" [empty]="!promotions.data()?.length" heading="No promotions" text="Add a percentage discount for a period." />
  @for (p of promotions.data() ?? []; track p.id) {<div class="row"><div><strong>{{ p.name }} · {{ p.percentOff }}% off</strong><small>{{ p.startsAt | when }} to {{ p.endsAt | when }} · from {{ p.minimumSubtotalMinor | money }}{{ p.active ? '' : ' · switched off' }}</small></div><div class="actions"><button type="button" class="button secondary" [attr.aria-label]="'Edit ' + p.name" (click)="edit(p)">Edit</button><button type="button" class="button secondary" [disabled]="action.busy()" [attr.aria-busy]="action.busyFor(p.id) || null" (click)="remove(p.id)">{{ removing() === p.id ? 'Really delete?' : 'Delete' }}</button></div></div>}</section>
<form class="panel form" [formGroup]="form" (ngSubmit)="save()" novalidate><h2>{{ editing() ? 'Edit promotion' : 'New promotion' }}</h2><label>Name<input formControlName="name" maxlength="100"></label><app-field-error [show]="form.controls.name.touched && form.controls.name.invalid" text="Give the promotion a name." />
  <div class="pair"><label>Percent off<input type="number" min="1" max="90" formControlName="percentOff"></label><label>Minimum order (GHS)<input formControlName="minimum" inputmode="decimal"></label></div><app-field-error [show]="form.controls.percentOff.invalid" text="Use a percentage from 1 to 90." />
  <div class="pair"><label>First day<input type="date" formControlName="from"></label><label>Last day<input type="date" formControlName="until"></label></div><app-field-error [show]="form.hasError('dates')" text="The last day must not be before the first day." />
  <label class="check"><input type="checkbox" formControlName="active"> Switched on</label>@if (problem(); as text) {<small class="field-error" role="alert">{{ text }}</small>}@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  <div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save promotion</button>@if (editing()) {<button type="button" class="button secondary" (click)="reset()">Cancel</button>}</div></form></div>` })
export class Promotions {
  private readonly api = inject(Api);
  readonly promotions = new Live(() => this.api.promotions()); readonly action = new Action();
  readonly editing = signal<string | null>(null); readonly removing = signal<string | null>(null); readonly problem = signal<string | null>(null);
  readonly form = inject(NonNullableFormBuilder).group({ name: ['', [Validators.required, Validators.pattern(/\S/)]], percentOff: [10, [Validators.required, Validators.min(1), Validators.max(90)]], minimum: '0', from: accraDay(), until: accraDay(7), active: true }, { validators: inOrder });
  edit(p: Promotion) { this.editing.set(p.id); this.form.setValue({ name: p.name, percentOff: p.percentOff, minimum: fromMinor(p.minimumSubtotalMinor), from: p.startsAt.slice(0, 10), until: p.endsAt.slice(0, 10), active: p.active }); }
  reset() { this.editing.set(null); this.form.reset(); }
  save() {
    this.form.markAllAsTouched();
    const v = this.form.getRawValue(), minimum = toMinor(v.minimum);
    this.problem.set(minimum === null ? 'Enter the minimum order as an amount such as 50 or 0.' : null);
    if (this.form.invalid || minimum === null) return;
    this.action.run(this.api.savePromotion(this.editing(), { name: v.name.trim(), percentOff: v.percentOff, minimumSubtotalMinor: minimum, startsAt: `${v.from}T00:00:00Z`, endsAt: `${v.until}T23:59:59Z`, active: v.active }), () => { this.reset(); this.promotions.reload(); });
  }
  remove(id: string) { if (this.removing() !== id) return this.removing.set(id); this.action.run(this.api.deletePromotion(id), () => this.promotions.reload(), id); this.removing.set(null); }
}
