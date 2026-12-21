import { Component, inject, input, output } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Api } from '../../core/services/api';
import { Action, Live } from '../../core/services/live';
import { State } from '../../shared/components/state';
import { WhenPipe } from '../../shared/pipes/pipes';
@Component({ selector: 'app-chat', imports: [ReactiveFormsModule, State, WhenPipe], template: `
<app-state [source]="messages" [empty]="!messages.data()?.length" heading="No messages" text="Older messages are removed after the retention period." />
<ol class="chat" aria-label="Conversation">@for (message of messages.data() ?? []; track message.id) {<li [class.ours]="message.direction === 'Outbound'"><p>{{ message.content }}</p><small>{{ message.direction === 'Outbound' ? 'Restaurant' : 'Customer' }} · {{ message.timestamp | when }}</small></li>}</ol>
@if (withStaff()) {<form class="form" (submit)="$event.preventDefault(); send()"><label>Your reply<textarea rows="3" maxlength="1000" [formControl]="text"></textarea></label>
  <p class="muted">WhatsApp only delivers replies within 24 hours of the customer's last message.</p>
  <div class="actions"><button class="button primary" [disabled]="action.busy() || text.invalid" [attr.aria-busy]="action.busy() || null">Send reply</button><button type="button" class="button secondary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null" (click)="finish()">Hand back to assistant</button></div></form>}
@else {<button type="button" class="button secondary" [disabled]="action.busy()" [attr.aria-busy]="action.busy() || null" (click)="take()">Take over this chat</button>}
@if (action.error(); as error) {<p class="notice warning" role="alert">{{ error }}</p>}` })
export class Chat {
  readonly sessionId = input.required<string>(); readonly withStaff = input.required<boolean>();
  readonly changed = output<void>();
  private readonly api = inject(Api);
  readonly action = new Action();
  readonly text = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/\S/)] });
  readonly messages = new Live(() => this.api.messages(this.sessionId()), 10_000, () => this.sessionId());
  send() { if (this.text.valid) this.action.run(this.api.reply(this.sessionId(), this.text.value.trim()), () => { this.text.reset(); this.messages.reload(); }); }
  take() { this.action.run(this.api.handOff(this.sessionId(), 'Taken over by staff'), () => this.changed.emit()); }
  finish() { this.action.run(this.api.resolveHandoff(this.sessionId()), () => this.changed.emit()); }
}
