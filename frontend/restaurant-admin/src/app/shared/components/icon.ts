import { Component, computed, input } from '@angular/core';

// Line icons on a 24-unit grid.
const PATHS = {
  grid: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z',
  bag: 'M5 8h14l1 12a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1zM8 8V7a4 4 0 0 1 8 0v1',
  flame: 'M12 3c1 4 6 6 6 11a6 6 0 0 1-12 0c0-2 1-3.500 2-4.500 0 2 1 3 2 3 1.500-2 .5-5.500 2-9.500z',
  receipt: 'M6 3h12v18l-3-2-3 2-3-2-3 2zM9 8h6M9 12h6',
  chat: 'M4 5h16v11H10l-4 4v-4H4zM8 9h8M8 12h5',
  people: 'M9 11a3.500 3.500 0 1 0 0-7 3.500 3.500 0 0 0 0 7zM2.500 20c0-3.500 3-5.500 6.500-5.500s6.500 2 6.500 5.500M16 4.500a3.500 3.500 0 0 1 0 6M18 15c2 .7 3.500 2.300 3.500 5',
  menu: 'M7 3v7a2.500 2.500 0 0 1-5 0V3M4.500 3v18M17 13V3c-3 1-4.500 4-4.500 10zM17 13v8',
  chart: 'M4 4h16v16H4zM8 16v-4M12 16V8M16 16v-6',
  alert: 'M12 3l9.500 17h-19zM12 10v4M12 17v.010',
  gear: 'M4 7h9M17 7h3M4 17h3M11 17h9M15 9a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM9 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z',
  key: 'M8 19a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM11 12l8-8M16 7l3 3',
  list: 'M9 6h11M9 12h11M9 18h11M4.500 6v.010M4.500 12v.010M4.500 18v.010',
  search: 'M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14zM16 16l4.500 4.500',
  bars: 'M4 7h16M4 12h16M4 17h16',
  coins: 'M3 6h18v12H3zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM6.500 12v.010M17.500 12v.010',
  clock: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 7v5l3 2',
  star: 'M12 3l2.700 5.800 6.300.8-4.600 4.300 1.200 6.200L12 17l-5.600 3.100 1.200-6.200L3 9.600l6.300-.8z',
  exit: 'M14 4h5v16h-5M4 12h11M11 8l4 4-4 4',
  refresh: 'M20 11a8 8 0 0 0-14.500-3.500L4 9M4 4v5h5M4 13a8 8 0 0 0 14.500 3.500L20 15M20 20v-5h-5',
};
export type IconName = keyof typeof PATHS;
/** Decorative only: the text beside it carries the meaning. */
@Component({ selector: 'app-icon', template: `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path [attr.d]="path()" /></svg>` })
export class Icon { readonly name = input.required<IconName>(); readonly path = computed(() => PATHS[this.name()]); }
