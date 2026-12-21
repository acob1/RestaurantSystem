import { Component, computed, input } from '@angular/core';
import { Live } from '../../core/services/live';
import { label } from '../pipes/pipes';

/** Loading, error and empty presentation for a Live source. Content itself stays in the page. */
@Component({ selector: 'app-state', template: `
@if (source().error(); as error) {
  <div class="notice warning" role="alert"><p><strong>{{ source().data() ? 'This may be out of date.' : 'This could not be loaded.' }}</strong> {{ error }}</p>
    <button type="button" class="button secondary" (click)="source().reload()" [disabled]="source().loading()" [attr.aria-busy]="source().loading() || null">Try again</button></div>
} @else if (source().loading() && !source().data()) {
  <div role="status" class="skeleton"><span class="sr-only">Loading…</span>@for (line of [1, 2, 3, 4]; track line) {<div></div>}</div>
} @else if (empty()) {
  <div class="empty"><h2>{{ heading() }}</h2><p>{{ text() }}</p></div>
}` })
export class State {
  readonly source = input.required<Live<unknown>>();
  readonly empty = input(false);
  readonly heading = input('Nothing here yet');
  readonly text = input('');
}

const GOOD = ['Paid', 'Ready', 'Completed', 'Verified', 'Active', 'Applied', 'Available'];
const BUSY = ['Accepted', 'Preparing', 'OutForDelivery', 'HandedOff'];
const BAD = ['Cancelled', 'Expired', 'Failed', 'Refunded', 'Mismatch', 'RefundProblem', 'Dead', 'Unavailable'];
@Component({ selector: 'app-chip', template: `<span class="chip" [class.ok]="tone() === 'ok'" [class.bad]="tone() === 'bad'" [class.busy]="tone() === 'busy'">{{ text() }}</span>` })
export class Chip {
  readonly value = input.required<string>();
  readonly text = computed(() => label(this.value()));
  readonly tone = computed(() => GOOD.includes(this.value()) ? 'ok' : BAD.includes(this.value()) ? 'bad' : BUSY.includes(this.value()) ? 'busy' : 'wait');
}

@Component({ selector: 'app-field-error', template: `@if (show()) {<small class="field-error" role="alert">{{ text() }}</small>}` })
export class FieldError { readonly show = input(false); readonly text = input.required<string>(); }
