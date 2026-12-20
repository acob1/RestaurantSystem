import { Component, inject, signal } from '@angular/core';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { Pager } from '../../shared/components/pager';
import { State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
@Component({ selector: 'app-activity', imports: [State, Pager, WhenPipe], template: `
<div class="page-heading"><div><h1>Audit log</h1><p>Who changed what. Entries cannot be edited here.</p></div></div><section class="panel"><app-state [source]="entries" [empty]="!entries.data()?.items?.length" />
@if (entries.data(); as page) {<div class="table-scroll"><table><thead><tr><th>When</th><th>Who</th><th>Action</th><th>On</th><th>Detail</th></tr></thead><tbody>@for (entry of page.items; track entry.id) {<tr><td>{{ entry.occurredAt | when }}</td><td>{{ entry.actorName }}</td><td>{{ entry.action }}</td><td>{{ entry.resourceType }}</td><td>{{ entry.detail }}</td></tr>}</tbody></table></div><app-pager [page]="page.pageNumber" [size]="page.pageSize" [total]="page.total" (move)="page$.set($event); entries.reload()" />}</section>` })
export class Activity { private readonly api = inject(Api); readonly page$ = signal(1); readonly entries = new Live(() => this.api.audit(this.page$())); }
