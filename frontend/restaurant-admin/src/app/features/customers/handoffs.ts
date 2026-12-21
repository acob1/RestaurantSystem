import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/services/api';
import { Live } from '../../core/services/live';
import { State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
import { Chat } from './chat';
@Component({ selector: 'app-handoffs', imports: [RouterLink, State, Chat, WhenPipe], template: `
<div class="page-heading"><div><h1>Waiting for staff</h1><p>The assistant stays silent in these chats until you hand them back.</p></div></div>
<app-state [source]="waiting" [empty]="!waiting.data()?.length" heading="Nobody is waiting" text="Customers who ask for a person appear here." />
@if (waiting.data()?.length) {<div class="columns chats"><ul class="review-list">@for (chat of waiting.data(); track chat.sessionId) {<li><button type="button" class="panel chat-pick" [class.active]="current().sessionId === chat.sessionId" (click)="selected.set(chat.sessionId)"><strong>{{ chat.customer }}</strong><small>{{ chat.reason }} · {{ chat.lastMessageAt | when }}</small><span>{{ chat.lastMessage }}</span></button></li>}</ul>
  @if (current(); as chat) {<section class="panel"><div class="row"><h2>{{ chat.customer }}</h2><a class="link" [routerLink]="['/customers', chat.customerId]">Open customer</a></div><app-chat [sessionId]="chat.sessionId" [withStaff]="true" (changed)="waiting.reload()" /></section>}</div>}` })
export class Handoffs {
  private readonly api = inject(Api);
  readonly waiting = new Live(() => this.api.handoffs(), 15_000);
  readonly selected = signal<string | null>(null);
  readonly current = computed(() => { const all = this.waiting.data() ?? []; return all.find(x => x.sessionId === this.selected()) ?? all[0] ?? null; });
}
