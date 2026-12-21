import { HttpEventType } from '@angular/common/http';
import { Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { tap } from 'rxjs';
import { Api } from '../../core/services/api';
import { Action } from '../../core/services/live';
import { Category, MenuItem, MenuOption, SaveOption } from '../../shared/models/models';
import { FieldError } from '../../shared/components/state';
import { fromMinor, toMinor } from '../../shared/pipes/pipes';
const price = (control: AbstractControl<string>) => { const minor = toMinor(control.value); return minor === null || minor === 0 ? { price: true } : null; };
const optionPrice = (control: AbstractControl<string>) => toMinor(control.value) === null ? { price: true } : null;
const whole = Validators.pattern(/^\d{0,6}$/);
export const MAX_IMAGE_BYTES = 5 * 1024 * 1024;
@Component({ selector: 'app-item-form', imports: [ReactiveFormsModule, FieldError], template: `
<form class="panel form" [formGroup]="form" (ngSubmit)="save()" novalidate><h2>{{ saved() ? 'Edit dish' : 'New dish' }}</h2>
  <div class="pair"><label>Name<input formControlName="name" maxlength="160"></label><label>Category<select formControlName="categoryId">@for (c of categories(); track c.id) {<option [value]="c.id">{{ c.name }}</option>}</select></label></div>
  <app-field-error [show]="bad('name')" text="Give the dish a name." />
  <label>Description<textarea rows="2" formControlName="description" maxlength="1000"></textarea></label>
  <div class="pair"><label>Price (GHS)<input formControlName="price" inputmode="decimal" placeholder="45.00"></label><label>Preparation time (minutes)<input formControlName="minutes" inputmode="numeric"></label><label>Stock <span class="muted">(leave empty if not tracked)</span><input formControlName="stock" inputmode="numeric"></label></div>
  <app-field-error [show]="bad('price')" text="Enter a price above zero, such as 45 or 45.50." /><app-field-error [show]="bad('minutes') || bad('stock')" text="Use whole numbers." />
  <label>Allergens<input formControlName="allergens" maxlength="300" placeholder="Peanuts, fish"></label>
  <label class="check"><input type="checkbox" formControlName="available"> Available to order</label>
  @for (group of groups; track group.key) {<fieldset><legend>{{ group.title }}</legend><p class="muted">{{ group.help }}</p>
    @for (option of form.controls[group.key].controls; track option) {<div class="option" [formGroup]="option"><label>Name<input formControlName="name" maxlength="80"></label><label>Price (GHS)<input formControlName="price" inputmode="decimal"></label><label class="check"><input type="checkbox" formControlName="available"> Available</label><button type="button" class="button secondary" [attr.aria-label]="'Remove ' + (option.controls.name.value || group.one)" (click)="form.controls[group.key].removeAt($index)">Remove</button></div>
      <app-field-error [show]="option.touched && option.invalid" text="Enter a name and a price such as 5 or 5.50." />}
    <button type="button" class="button secondary" (click)="form.controls[group.key].push(option())">Add {{ group.one }}</button></fieldset>}
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (message(); as text) {<p class="notice" role="status">{{ text }}</p>}
  <div class="actions"><button class="button primary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null">Save dish</button><button type="button" class="button secondary" (click)="closed.emit(null)">Back to menu</button>@if (saved()) {<button type="button" class="button danger" [disabled]="action.busy()" (click)="removing.set(true)">Delete</button>}</div>
  @if (removing()) {<div class="notice warning" role="alertdialog" aria-label="Confirm deletion"><p>Delete {{ saved()?.name }}? Past orders keep it.</p><div class="actions"><button type="button" class="button danger" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null" (click)="remove()">Delete dish</button><button type="button" class="button secondary" (click)="removing.set(false)">Keep</button></div></div>}</form>
<section class="panel form"><h2>Photo</h2>@if (!saved()) {<p class="muted">Save the dish first, then add a photo.</p>} @else {
  @if (preview() ?? saved()?.imageUrl; as url) {<img class="photo" [src]="url" alt="Dish photo preview">}
  <label>Choose a photo <span class="muted">(JPEG, PNG or WebP, up to 5 MB)</span><input type="file" accept="image/jpeg,image/png,image/webp" (change)="choose($event)"></label>
  @if (progress() !== null) {<progress max="100" [value]="progress()" aria-label="Upload progress"></progress>}@if (upload.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
  <div class="actions">@if (file()) {<button type="button" class="button primary" [disabled]="upload.busy()" [attr.aria-busy]="upload.busy() || null" (click)="send()">{{ upload.busy() ? 'Uploading…' : 'Upload photo' }}</button>}@if (saved()?.imageUrl && !file()) {<button type="button" class="button secondary" [disabled]="upload.busy()" [attr.aria-busy]="upload.busy() || null" (click)="clearImage()">Remove photo</button>}</div>}</section>` })
export class ItemForm implements OnInit {
  readonly item = input.required<MenuItem | null>(); readonly categories = input.required<Category[]>(); /** Emits a message for the menu list, or null when nothing changed. */ readonly closed = output<string | null>();
  private readonly api = inject(Api); private readonly build = inject(NonNullableFormBuilder);
  readonly action = new Action(); readonly upload = new Action();
  readonly saved = signal<MenuItem | null>(null); readonly message = signal<string | null>(null); readonly removing = signal(false);
  readonly file = signal<File | null>(null); readonly preview = signal<string | null>(null); readonly progress = signal<number | null>(null);
  readonly groups = [{ key: 'variants', title: 'Sizes', one: 'size', help: 'A size replaces the dish price. Customers must pick one.' }, { key: 'addons', title: 'Extras', one: 'extra', help: 'Extras are added to the price.' }] as const;
  readonly form = this.build.group({ name: ['', [Validators.required, Validators.pattern(/\S/)]], categoryId: ['', Validators.required], description: '', price: ['', price], minutes: ['', whole], stock: ['', whole], allergens: '', available: true,
    variants: this.build.array([this.option()]), addons: this.build.array([this.option()]) });
  constructor() { inject(DestroyRef).onDestroy(() => this.setPreview(null)); }
  ngOnInit() { this.saved.set(this.item()); this.fill(this.item()); }
  option(option?: MenuOption) { return this.build.group({ id: [option?.id ?? null as string | null], name: [option?.name ?? '', [Validators.required, Validators.pattern(/\S/)]], price: [option ? fromMinor(option.priceMinor) : '', optionPrice], available: option?.available ?? true }); }
  bad(name: 'name' | 'price' | 'minutes' | 'stock') { const control = this.form.controls[name]; return control.touched && control.invalid; }
  private fill(item: MenuItem | null) {
    for (const key of ['variants', 'addons'] as const) { const list = this.form.controls[key]; list.clear(); for (const option of item?.[key] ?? []) list.push(this.option(option)); }
    this.form.patchValue(item ? { name: item.name, categoryId: item.categoryId, description: item.description, price: fromMinor(item.priceMinor), minutes: item.preparationMinutes?.toString() ?? '', stock: item.stockQuantity?.toString() ?? '', allergens: item.allergens ?? '', available: item.available }
      : { categoryId: this.categories()[0]?.id ?? '' });
  }
  save() {
    this.form.markAllAsTouched(); this.message.set(null);
    if (this.form.invalid) return;
    const v = this.form.getRawValue(), options = (list: typeof v.variants): SaveOption[] => list.map(x => ({ id: x.id, name: x.name.trim(), priceMinor: toMinor(x.price) ?? 0, available: x.available })), number = (text: string) => text ? Number(text) : null;
    this.action.run(this.api.saveItem(this.saved()?.id ?? null, { categoryId: v.categoryId, name: v.name.trim(), description: v.description.trim() || null, priceMinor: toMinor(v.price) ?? 0, available: v.available, allergens: v.allergens.trim() || null,
      preparationMinutes: number(v.minutes), stockQuantity: number(v.stock), variants: options(v.variants), addons: options(v.addons) }), item => this.closed.emit(item.imageUrl ? `${item.name} saved.` : `${item.name} saved. Choose Edit to add a photo.`));
  }
  remove() { const item = this.saved(); if (item) this.action.run(this.api.deleteItem(item.id), () => this.closed.emit(`${item.name} deleted.`)); }
  choose(event: Event) {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.upload.error.set(null); this.progress.set(null); this.file.set(null); this.setPreview(null);
    if (!file) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type)) return this.upload.error.set('Choose a JPEG, PNG or WebP photo.');
    if (file.size > MAX_IMAGE_BYTES) return this.upload.error.set('The photo is larger than 5 MB.');
    this.file.set(file); this.setPreview(URL.createObjectURL(file));
  }
  send() {
    const item = this.saved(), file = this.file();
    if (!item || !file) return;
    let updated: MenuItem | null = null;
    this.upload.run(this.api.uploadImage(item.id, file).pipe(tap(event => {
      if (event.type === HttpEventType.UploadProgress) this.progress.set(event.total ? Math.round(event.loaded * 100 / event.total) : null);
      if (event.type === HttpEventType.Response) updated = event.body;
    })), () => { if (updated) { this.saved.set(updated); this.file.set(null); this.setPreview(null); this.progress.set(null); this.message.set('Photo saved.'); } });
  }
  clearImage() { const item = this.saved(); if (item) this.upload.run(this.api.removeImage(item.id), updated => this.saved.set(updated)); }
  private setPreview(url: string | null) { const old = this.preview(); if (old) URL.revokeObjectURL(old); this.preview.set(url); }
}
