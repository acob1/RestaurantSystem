import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { Auth } from '../../core/auth/auth';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { MenuItem } from '../../shared/models/models';
import { Pager } from '../../shared/components/pager';
import { State } from '../../shared/components/state';
import { MoneyPipe } from '../../shared/pipes/pipes';
import { Categories } from './categories';
import { ItemForm } from './item-form';
import { Promotions } from './promotions';
@Component({ selector: 'app-menu', imports: [ReactiveFormsModule, State, Pager, Categories, Promotions, ItemForm, MoneyPipe], template: `
<div class="page-heading"><div><h1>Menu</h1><p>Changes reach WhatsApp customers straight away.</p></div>@if (canEdit && tab() === 'dishes' && !editing()) {<button type="button" class="button primary" [disabled]="!view.data()?.categories?.length" (click)="editing.set('new')">Add dish</button>}</div>
@if (canEdit) {<div class="tabs" role="group" aria-label="Menu sections">@for (item of tabs; track item[0]) {<button type="button" [class.active]="tab() === item[0]" [attr.aria-pressed]="tab() === item[0]" (click)="open(item[0])">{{ item[1] }}</button>}</div>}
@if (tab() === 'categories') {<app-categories />} @else if (tab() === 'promotions') {<app-promotions />} @else if (editing(); as item) {
  <app-item-form [item]="item === 'new' ? null : item" [categories]="view.data()?.categories ?? []" (closed)="close($event)" />
} @else {<section class="panel">
  <div class="toolbar"><label>Find a dish<input type="search" [formControl]="search"></label><label>Category<select [formControl]="category"><option value="">All categories</option>@for (c of view.data()?.categories ?? []; track c.id) {<option [value]="c.id">{{ c.name }}</option>}</select></label></div>
  <app-state [source]="view" [empty]="!shown().length" [heading]="view.data()?.menu?.items?.length ? 'No dishes match your search' : 'Your menu is empty'" [text]="view.data()?.menu?.items?.length ? 'Try another name or category.' : 'Add a category first, then your first dish.'" />
  @if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}@if (notice(); as text) {<p class="notice" role="status">{{ text }}</p>}
  @if (shown().length) {<div class="table-scroll"><table><thead><tr><th>Dish</th><th>Category</th><th>Price</th><th>Stock</th><th>Availability</th>@if (canEdit) {<th><span class="sr-only">Actions</span></th>}</tr></thead><tbody>
    @for (item of shown(); track item.id) {<tr><td><div class="dish">@if (item.imageUrl) {<img [src]="item.imageUrl" alt="" loading="lazy">}<div><strong>{{ item.name }}</strong><small>{{ item.description }}</small>@if (item.variants.length) {<small>Sizes: {{ names(item.variants) }}</small>}@if (item.addons.length) {<small>Extras: {{ names(item.addons) }}</small>}</div></div></td>
      <td>{{ categoryName(item.categoryId) }}</td><td>{{ item.priceMinor | money }}</td><td>{{ item.stockQuantity ?? 'Not tracked' }}</td>
      <td><label class="check availability" [attr.aria-busy]="action.busyFor(item.id) || null"><input #box type="checkbox" [checked]="item.available" [disabled]="action.busy()" [attr.aria-label]="'Available: ' + item.name" (change)="box.checked = item.available; toggle(item)"> Available</label></td>
      @if (canEdit) {<td><button type="button" class="button secondary" [attr.aria-label]="'Edit ' + item.name" (click)="editing.set(item)">Edit</button></td>}</tr>}</tbody></table></div>}
  @if (view.data(); as data) { @if (data.menu.total > data.menu.pageSize) {<app-pager [page]="data.menu.pageNumber" [size]="data.menu.pageSize" [total]="data.menu.total" (move)="page.set($event); view.reload()" />} }</section>}` })
export class Menu {
  private readonly api = inject(Api);
  readonly canEdit = inject(Auth).can('menuEdit');
  readonly tabs = [['dishes', 'Dishes'], ['categories', 'Categories'], ['promotions', 'Promotions']] as const;
  readonly tab = signal<'dishes' | 'categories' | 'promotions'>('dishes');
  readonly editing = signal<MenuItem | 'new' | null>(null); readonly page = signal(1); readonly action = new Action();
  readonly search = new FormControl('', { nonNullable: true }); readonly category = new FormControl('', { nonNullable: true });
  private readonly query = toSignal(this.search.valueChanges, { initialValue: '' }); private readonly chosen = toSignal(this.category.valueChanges, { initialValue: '' });
  readonly view = new Live(() => forkJoin({ menu: this.api.menu(this.page()), categories: this.api.categories() }));
  readonly shown = computed(() => (this.view.data()?.menu.items ?? []).filter(x => x.name.toLowerCase().includes(this.query().trim().toLowerCase()) && (!this.chosen() || x.categoryId === this.chosen())));
  names(options: { name: string }[]) { return options.map(x => x.name).join(', '); }
  categoryName(id: string) { return this.view.data()?.categories.find(x => x.id === id)?.name ?? 'Uncategorized'; }
  open(tab: 'dishes' | 'categories' | 'promotions') { this.tab.set(tab); this.close(null); }
  readonly notice = signal<string | null>(null);
  close(message: string | null) { this.notice.set(message); this.editing.set(null); this.view.reload(); }
  toggle(item: MenuItem) { this.action.run(this.api.setAvailability(item.id, !item.available), () => this.view.reload(), item.id); }
}
