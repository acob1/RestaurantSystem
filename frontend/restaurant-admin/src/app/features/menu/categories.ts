import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Category } from '../../shared/models/models';
import { FieldError, State } from '../../shared/components/state';
@Component({ selector: 'app-categories', imports: [ReactiveFormsModule, State, FieldError], template: `
<div class="columns"><section class="panel"><h2>Categories</h2><app-state [source]="categories" [empty]="!categories.data()?.length" heading="No categories yet" text="Add one to start building the menu." />
  @for (category of categories.data() ?? []; track category.id) {<div class="row"><div><strong>{{ category.name }}</strong><small>Position {{ category.sortOrder }}</small></div><div class="actions"><button type="button" class="button secondary" [attr.aria-label]="'Edit ' + category.name" (click)="edit(category)">Edit</button><button type="button" class="button secondary" [disabled]="action.busy()" [attr.aria-busy]="action.busyFor(category.id) || null" [attr.aria-label]="(removing() === category.id ? 'Confirm delete ' : 'Delete ') + category.name" (click)="remove(category.id)">{{ removing() === category.id ? 'Really delete?' : 'Delete' }}</button></div></div>}</section>
<form class="panel form" [formGroup]="form" (ngSubmit)="save()" novalidate><h2>{{ editing() ? 'Edit category' : 'New category' }}</h2><label>Name<input formControlName="name" maxlength="100"></label><app-field-error [show]="form.controls.name.touched && form.controls.name.invalid" text="Give the category a name." />
  <label>Position on the menu<input type="number" min="0" max="1000" formControlName="sortOrder"></label>@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (saved(); as name) {<p class="notice" role="status">{{ name }} saved.</p>}
  <div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">{{ action.busy() ? 'Saving…' : 'Save category' }}</button>@if (editing()) {<button type="button" class="button secondary" (click)="reset()">Cancel</button>}</div></form></div>` })
export class Categories {
  private readonly api = inject(Api);
  readonly categories = new Live(() => this.api.categories()); readonly action = new Action();
  readonly editing = signal<string | null>(null); readonly removing = signal<string | null>(null); readonly saved = signal<string | null>(null);
  readonly form = inject(NonNullableFormBuilder).group({ name: ['', [Validators.required, Validators.pattern(/\S/)]], sortOrder: [0, [Validators.required, Validators.min(0), Validators.max(1000)]] });
  edit(category: Category) { this.saved.set(null); this.editing.set(category.id); this.removing.set(null); this.form.setValue({ name: category.name, sortOrder: category.sortOrder }); }
  reset() { this.editing.set(null); this.form.reset(); }
  save() { this.saved.set(null); this.form.markAllAsTouched(); if (this.form.valid) { const { name, sortOrder } = this.form.getRawValue(); this.action.run(this.api.saveCategory(this.editing(), { name: name.trim(), sortOrder }), () => { this.reset(); this.saved.set(name.trim()); this.categories.reload(); }); } }
  remove(id: string) { if (this.removing() !== id) return this.removing.set(id); this.action.run(this.api.deleteCategory(id), () => this.categories.reload(), id); this.removing.set(null); }
}
