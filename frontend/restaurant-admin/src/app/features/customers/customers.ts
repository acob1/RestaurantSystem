import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { debounceTime } from 'rxjs';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { Pager } from '../../shared/components/pager';
import { State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
@Component({ selector: 'app-customers', imports: [ReactiveFormsModule, RouterLink, State, Pager, WhenPipe], template: `
<div class="page-heading"><div><h1>Customers</h1><p>People who have messaged the restaurant on WhatsApp.</p></div></div>
<section class="panel"><div class="toolbar"><label>Search<input type="search" [formControl]="search" placeholder="Name or phone"></label></div>
<app-state [source]="customers" [empty]="!customers.data()?.items?.length" heading="No customers found" text="Customers are added when they first send a message." />
@if (customers.data(); as page) { @if (page.items.length) {<div class="table-scroll"><table><thead><tr><th>Name</th><th>WhatsApp</th><th>First contact</th><th>Last active</th></tr></thead><tbody>
  @for (customer of page.items; track customer.id) {<tr><td><a class="link" [routerLink]="['/customers', customer.id]">{{ customer.name || 'Unnamed' }}</a></td><td>{{ customer.whatsAppId }}</td><td class="nowrap">{{ customer.createdAt | when }}</td><td class="nowrap">{{ customer.lastActiveAt | when }}</td></tr>}</tbody></table></div>
  <app-pager [page]="page.pageNumber" [size]="page.pageSize" [total]="page.total" (move)="go($event)" />} }</section>` })
export class Customers {
  private readonly api = inject(Api);
  readonly page = signal(1); readonly search = new FormControl('', { nonNullable: true });
  readonly customers = new Live(() => this.api.customers(this.page(), this.search.value));
  constructor() { this.search.valueChanges.pipe(debounceTime(300), takeUntilDestroyed()).subscribe(() => this.go(1)); }
  go(page: number) { this.page.set(page); this.customers.reload(); }
}
