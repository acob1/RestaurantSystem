import { Component, computed, input, signal } from '@angular/core';
import { ReportDay } from '../models/models';
import { formatMoney } from '../pipes/pipes';

const format = (day: string, options: Intl.DateTimeFormatOptions) => new Intl.DateTimeFormat('en-GB', { timeZone: 'UTC', ...options }).format(new Date(`${day}T00:00:00Z`));
/** A round step that splits the axis into at most four parts. Pesewas in, pesewas out. */
export function axisStep(maxMinor: number) {
  const rough = Math.max(maxMinor, 400) / 4, power = 10 ** Math.floor(Math.log10(rough));
  return [1, 2, 5, 10].map(x => x * power).find(x => x >= rough)!;
}
/** Verified revenue per day, optionally against the same number of days before. */
@Component({ selector: 'app-trend', template: `
@if (compared()) {<div class="legend"><span><i class="key-bar"></i>This period</span><span><i class="key-line"></i>Previous period</span></div>}
<div class="trend" tabindex="0" role="group" [attr.aria-label]="'Revenue by day. Use the left and right arrow keys to read each day.'" (keydown)="step($event)" (blur)="active.set(null)" (pointerleave)="active.set(null)">
  <div class="plot">
    @for (tick of ticks(); track tick.value) {<div class="tick" [style.bottom.%]="tick.at"><span>{{ tick.text }}</span></div>}
    <div class="bars">@for (bar of bars(); track bar.day) {<div class="slot" [class.on]="active() === $index" (pointerenter)="active.set($index)" (pointerdown)="active.set($index)"><div class="bar" [style.height.%]="bar.height"></div></div>}</div>
    @if (compared()) {<svg viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true"><polyline [attr.points]="line()" /></svg>}
    @if (nothing()) {<p class="plot-empty">No verified payments in this period</p>}
    @if (point(); as p) {<div class="tip" [class.left]="p.at > 60" [style.left.%]="p.at"><strong>{{ p.value }}</strong><span>{{ p.day }}</span>@if (p.before) {<span>{{ p.before }}</span>}</div>}
  </div>
  <div class="days" aria-hidden="true">@for (bar of bars(); track bar.day) {<span>{{ $index % every() === 0 ? bar.short : '' }}</span>}</div>
  <p class="sr-only" aria-live="polite">@if (point(); as p) {{{ p.day }}: {{ p.value }}. {{ p.before }}}</p>
</div>` })
export class Trend {
  readonly days = input.required<ReportDay[]>();
  readonly previous = input<ReportDay[]>([]);
  readonly active = signal<number | null>(null);
  readonly compared = computed(() => this.previous().length > 1 && this.previous().length === this.days().length);
  readonly nothing = computed(() => [...this.days(), ...this.previous()].every(x => !x.revenueMinor));
  private readonly top = computed(() => { const max = Math.max(0, ...[...this.days(), ...this.previous()].map(x => x.revenueMinor)), step = axisStep(max); return { step, max: step * Math.max(1, Math.ceil(max / step)) }; });
  readonly ticks = computed(() => { const { step, max } = this.top(); return Array.from({ length: Math.round(max / step) + 1 }, (_, i) => ({ value: i * step, at: i * step / max * 100, text: (i * step / 100).toLocaleString('en-GB') })); });
  readonly bars = computed(() => this.days().map(x => ({ day: x.day, short: format(x.day, { day: 'numeric', month: 'short' }), height: x.revenueMinor / this.top().max * 100 })));
  readonly every = computed(() => Math.ceil(this.days().length / 7));
  readonly line = computed(() => this.previous().map((x, i, all) => `${(i + 0.5) / all.length * 100},${100 - x.revenueMinor / this.top().max * 100}`).join(' '));
  readonly point = computed(() => {
    const index = this.active(), day = index === null ? undefined : this.days()[index];
    if (index === null || !day) return null;
    const before = this.compared() ? this.previous()[index] : null;
    return { at: (index + 0.5) / this.days().length * 100, value: formatMoney(day.revenueMinor), day: format(day.day, { weekday: 'short', day: 'numeric', month: 'short' }),
      before: before ? `${format(before.day, { day: 'numeric', month: 'short' })}: ${formatMoney(before.revenueMinor)}` : '' };
  });
  step(event: KeyboardEvent) {
    const move = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0, last = this.days().length - 1;
    if (!move) return;
    event.preventDefault();
    this.active.update(x => x === null ? (move > 0 ? 0 : last) : Math.min(last, Math.max(0, x + move)));
  }
}
