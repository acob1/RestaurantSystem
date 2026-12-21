import { Component, inject, signal } from '@angular/core';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { Chip, State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
const SOURCES: Record<string, string> = { notification: 'WhatsApp notification', payment: 'Paystack notification', whatsapp: 'Incoming WhatsApp message' };
@Component({ selector: 'app-events', imports: [State, Chip, WhenPipe], template: `
<div class="page-heading"><div><h1>Failed events</h1><p>“Uncertain” means a message may already have arrived. Check the WhatsApp chat before sending it again.</p></div></div>
<app-state [source]="events" [empty]="!events.data()?.length" heading="Nothing needs attention" text="Messages and payment notifications are up to date." />@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}
<ul class="review-list">@for (event of events.data() ?? []; track event.id) {<li class="panel row"><div><strong>{{ name(event.source) }}</strong><small>{{ event.type }} · {{ event.createdAt | when }} · {{ event.attempts }} {{ event.attempts === 1 ? 'attempt' : 'attempts' }}@if (event.error) { · {{ event.error }}}</small></div><div class="actions"><app-chip [value]="event.state" />
  @if (asking() === event.id) {<button type="button" class="button danger" [disabled]="action.busy()" [attr.aria-busy]="action.busyFor(event.id) || null" (click)="retry(event.id)">Yes, try again</button><button type="button" class="button secondary" (click)="asking.set(null)">Back</button>} @else {<button type="button" class="button secondary" (click)="asking.set(event.id)">Try again…</button>}</div></li>}</ul>` })
export class Events {
  private readonly api = inject(Api);
  readonly events = new Live(() => this.api.events(), 30_000); readonly action = new Action(); readonly asking = signal<string | null>(null);
  name(source: string) { return SOURCES[source] ?? source; }
  retry(id: string) { this.action.run(this.api.retryEvent(id), () => { this.asking.set(null); this.events.reload(); }, id); }
}
