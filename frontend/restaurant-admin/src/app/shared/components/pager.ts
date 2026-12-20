import { Component, computed, input, output } from '@angular/core';
@Component({ selector: 'app-pager', template: `
<div class="pagination"><span>{{ total() }} in total</span><div>
  <button type="button" class="button secondary" [disabled]="page() === 1" (click)="move.emit(page() - 1)">Previous</button><span>Page {{ page() }} of {{ pages() }}</span>
  <button type="button" class="button secondary" [disabled]="page() >= pages()" (click)="move.emit(page() + 1)">Next</button></div></div>` })
export class Pager {
  readonly page = input.required<number>(); readonly size = input.required<number>(); readonly total = input.required<number>();
  readonly move = output<number>();
  readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.size())));
}
