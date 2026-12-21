import { DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, Subject, catchError, filter, finalize, interval, merge, startWith, switchMap, tap } from 'rxjs';
import { explain } from './errors';

/**
 * Loads data and optionally keeps it fresh by polling. Polling pauses while the tab is hidden or a request is still running,
 * so a slow or sleeping server is never flooded. With a key (such as a route input) loading starts once the key is known and restarts when it changes. After a failed refresh the last good data stays visible next to the error.
 */
export class Live<T> {
  readonly data = signal<T | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(true);
  private readonly again = new Subject<void>();
  private busy = false;

  constructor(load: () => Observable<T>, everyMs = 0, key?: () => unknown) {
    const ticks = everyMs ? interval(everyMs).pipe(filter(() => !this.busy && !document.hidden)) : EMPTY;
    merge(key ? this.again : this.again.pipe(startWith(undefined)), ticks).pipe(
      switchMap(() => {
        this.busy = true;
        return load().pipe(
          tap(value => { this.data.set(value); this.error.set(null); }),
          catchError((error: unknown) => { this.error.set(explain(error)); return EMPTY; }),
          finalize(() => { this.busy = false; this.loading.set(false); }));
      }),
      takeUntilDestroyed(inject(DestroyRef))).subscribe();
    if (key) effect(() => { key(); untracked(() => this.reload(true)); });
  }
  reload(clear = false) { if (clear) this.data.set(null); this.loading.set(true); this.again.next(); }
}

/** Runs one change at a time and keeps its outcome for display. */
export class Action {
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  /** Which row's request is running, so only that row's button shows the loader. */
  private readonly key = signal<string | null>(null);
  private readonly destroy = inject(DestroyRef);
  busyFor(key: string) { return this.busy() && this.key() === key; }
  run<T>(request: Observable<T>, done: (value: T) => void, key: string | null = null) {
    if (this.busy()) return;
    this.busy.set(true);
    this.key.set(key);
    this.error.set(null);
    request.pipe(takeUntilDestroyed(this.destroy), finalize(() => { this.busy.set(false); this.key.set(null); })).subscribe({ next: done, error: (error: unknown) => this.error.set(explain(error)) });
  }
}
