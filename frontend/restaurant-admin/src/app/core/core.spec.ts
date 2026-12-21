import { HttpErrorResponse } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Subject } from 'rxjs';
import { Component } from '@angular/core';
import { API, configure, render, session } from '../testing';
import { Login } from '../features/auth/login';
import { Shell } from '../layouts/shell';
import { formatMoney, toMinor } from '../shared/pipes/pipes';
import { Auth, SessionStore } from './auth/auth';
import { allowed, signedIn } from './guards/guards';
import { Api } from './services/api';
import { explain } from './services/errors';
import { Action, Live } from './services/live';
import { RuntimeConfig } from './services/runtime-config';

@Component({ template: 'blank' }) class Blank {}
const tick = () => new Promise(resolve => setTimeout(resolve));

describe('signing in', () => {
  let http: HttpTestingController;
  beforeEach(() => { http = configure([], [{ path: 'login', component: Blank }, { path: 'orders', component: Blank }, { path: '', component: Blank }]); });
  afterEach(() => http.verify());

  it('validates before contacting the server', async () => {
    const view = await render(Login);
    view.click('Sign in');
    expect(view.text()).toContain('Enter your email address.');
    expect(view.text()).toContain('Enter your password.');
  });
  it('stores the session and returns to the requested page', async () => {
    const view = await render(Login, { returnUrl: '/orders' });
    view.type('[type=email]', 'ama@example.test'); view.type('[type=password]', 'secret');
    view.click('Sign in');
    const request = http.expectOne(`${API}/auth/login`);
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(session('Owner'));
    await tick();
    expect(TestBed.inject(Router).url).toBe('/orders');
    expect(JSON.parse(sessionStorage.getItem('restaurant.session')!).token).toBe('session-token');
    expect(localStorage.length).toBe(0);
  });
  it.each(['//evil.example', 'https://evil.example', '/\\evil.example', '/login'])('ignores the return address %s', async target => {
    const view = await render(Login, { returnUrl: target });
    view.type('[type=email]', 'ama@example.test'); view.type('[type=password]', 'secret'); view.click('Sign in');
    http.expectOne(`${API}/auth/login`).flush(session('Owner'));
    await tick();
    expect(TestBed.inject(Router).url).toBe('/');
  });
  it('shows a refusal and keeps nobody signed in', async () => {
    const view = await render(Login);
    view.type('[type=email]', 'ama@example.test'); view.type('[type=password]', 'wrong'); view.click('Sign in');
    http.expectOne(`${API}/auth/login`).flush({ detail: 'Email or password is incorrect.' }, { status: 401, statusText: 'Unauthorized' });
    view.update();
    expect(view.element.querySelector('[role=alert].notice')!.textContent).toContain('Email or password is incorrect.');
    expect(TestBed.inject(SessionStore).active).toBe(false);
  });
});

describe('guards', () => {
  const routes = [{ path: 'login', component: Blank }, { path: 'no-access', component: Blank }, { path: 'orders', component: Blank, canActivate: [signedIn] }, { path: 'payments', component: Blank, canActivate: [signedIn, allowed('payments')] }];
  it('sends visitors to sign-in and remembers the page', async () => {
    configure([], routes);
    await (await RouterTestingHarness.create()).navigateByUrl('/orders');
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Forders');
  });
  it.each([['Finance', '/payments'], ['Owner', '/payments'], ['Kitchen', '/no-access'], ['Support', '/no-access'], ['Manager', '/no-access']] as const)('takes %s to %s', async (role, url) => {
    configure([role], routes);
    await (await RouterTestingHarness.create()).navigateByUrl('/payments');
    expect(TestBed.inject(Router).url).toBe(url);
  });
  it('treats an expired saved session as signed out', () => {
    configure();
    sessionStorage.setItem('restaurant.session', JSON.stringify({ ...session('Owner'), expiresAt: '2020-01-01T00:00:00Z' }));
    expect(TestBed.inject(SessionStore).session()).toBeNull();
  });
});

describe('interceptor', () => {
  it('adds the token to API calls and ends the session on 401', async () => {
    const http = configure(['Owner'], [{ path: 'login', component: Blank }]);
    let failed = false;
    TestBed.inject(Api).overview().subscribe({ error: () => { failed = true; } });
    const request = http.expectOne(`${API}/overview`);
    expect(request.request.headers.get('Authorization')).toBe('Bearer session-token');
    request.flush(null, { status: 401, statusText: 'Unauthorized' });
    await tick();
    expect(failed).toBe(true);
    expect(TestBed.inject(SessionStore).session()).toBeNull();
    expect(TestBed.inject(Router).url).toContain('/login');
  });
  it('keeps the session when only a permission is missing', () => {
    const http = configure(['Kitchen']);
    TestBed.inject(Api).settings().subscribe({ error: () => undefined });
    http.expectOne(`${API}/settings`).flush(null, { status: 403, statusText: 'Forbidden' });
    expect(TestBed.inject(SessionStore).active).toBe(true);
  });
  it('never sends the token outside the API', () => {
    const http = configure(['Owner']);
    TestBed.inject(Api).ready().subscribe();
    expect(http.expectOne('https://api.example.com/health/ready').request.headers.has('Authorization')).toBe(false);
  });
});

describe('navigation', () => {
  const links = (element: HTMLElement) => [...element.querySelectorAll('nav a')].map(x => x.textContent!.trim());
  it.each([['Kitchen', ['Overview', 'Orders', 'Kitchen', 'Menu']], ['Finance', ['Overview', 'Orders', 'Payment review', 'Reports']], ['Support', ['Overview', 'Orders', 'Waiting for staff', 'Customers']]] as const)('offers %s only their pages', async (role, expected) => {
    const http = configure([role]);
    const view = await render(Shell);
    http.expectOne(`${API}/auth/me`).flush(session(role).staff);
    expect(links(view.element)).toEqual(expected);
  });
  it('shows how much is waiting without changing link names, and searches orders', async () => {
    const http = configure(['Owner'], [{ path: 'orders', component: Blank }]), view = await render(Shell);
    http.expectOne(`${API}/overview`).flush({ inKitchen: 4, paymentsUnderReview: 0, handoffsWaiting: 0, needsAttention: 0 }); view.update();
    const kitchen = view.element.querySelector('nav a[href="/kitchen"]')!;
    expect(kitchen.getAttribute('aria-description')).toBe('4 waiting'); expect(kitchen.querySelector('.count')!.getAttribute('aria-hidden')).toBe('true'); expect(view.element.querySelectorAll('.count')).toHaveLength(1);
    view.type('.quick-search input', ' Ama '); view.element.querySelector('.quick-search')!.dispatchEvent(new Event('submit', { cancelable: true })); await tick();
    expect(TestBed.inject(Router).url).toBe('/orders?search=Ama');
  });
  it('drops pages when the role was changed on the server', async () => {
    const http = configure(['Owner']);
    const view = await render(Shell);
    http.expectOne(`${API}/auth/me`).flush(session('Kitchen').staff);
    view.update();
    expect(links(view.element)).not.toContain('Payment review');
  });
  it('signs out even when the server is unreachable', async () => {
    const http = configure(['Owner'], [{ path: 'login', component: Blank }]);
    TestBed.inject(Auth).logout();
    http.expectOne(`${API}/auth/logout`).error(new ProgressEvent('offline'));
    await tick();
    expect(sessionStorage.getItem('restaurant.session')).toBeNull();
    expect(TestBed.inject(Router).url).toBe('/login');
  });
});

describe('loading data', () => {
  afterEach(() => vi.useRealTimers());
  const live = (load: () => Subject<number>, every = 0) => TestBed.runInInjectionContext(() => new Live(load, every));
  it('does not poll again while a request is still running', () => {
    vi.useFakeTimers(); configure();
    const calls: Subject<number>[] = [];
    live(() => { const call = new Subject<number>(); calls.push(call); return call; }, 1000);
    vi.advanceTimersByTime(5000);
    expect(calls).toHaveLength(1);
    calls[0].next(1); calls[0].complete();
    vi.advanceTimersByTime(1000);
    expect(calls).toHaveLength(2);
  });
  it('marks only the row whose action is running, until it finishes or fails', () => {
    configure(); const action = TestBed.runInInjectionContext(() => new Action());
    const first = new Subject<number>(); action.run(first, () => undefined, 'a');
    expect([action.busyFor('a'), action.busyFor('b'), action.busy()]).toEqual([true, false, true]);
    first.next(1); first.complete(); expect(action.busyFor('a')).toBe(false);
    const second = new Subject<number>(); action.run(second, () => undefined, 'b');
    second.error(new HttpErrorResponse({ status: 500 })); expect([action.busyFor('b'), action.busy()]).toEqual([false, false]);
  });
  it('keeps the last good data when a refresh fails', () => {
    configure();
    const calls: Subject<number>[] = [];
    const source = live(() => { const call = new Subject<number>(); calls.push(call); return call; });
    calls[0].next(7); calls[0].complete();
    source.reload(); calls[1].error(new HttpErrorResponse({ status: 0 }));
    expect([source.data(), source.loading()]).toEqual([7, false]);
    expect(source.error()).toContain('could not be reached');
  });
});

describe('errors and money', () => {
  it('explains problems without exposing server internals', () => {
    const http = (status: number, error: unknown) => explain(new HttpErrorResponse({ status, error }));
    expect(http(400, { error: 'Dish not found.' })).toBe('Dish not found.');
    expect(http(400, { errors: { Name: ['Name is required.'] } })).toBe('Name is required.');
    expect(http(500, { error: 'stack trace' })).not.toContain('stack');
    expect(http(403, null)).toContain('role');
    expect(http(429, null)).toContain('Wait');
  });
  it.each([['45', 4500], ['45.5', 4550], ['0.07', 7], ['19.99', 1999], ['', null], ['-1', null], ['1.234', null], ['1e3', null], ['1,000', null]] as const)('reads %s as %s pesewas', (text, minor) => expect(toMinor(text)).toBe(minor));
  it('formats pesewas exactly', () => expect([formatMoney(4505), formatMoney(123456789), formatMoney(-50)]).toEqual(['GHS 45.05', 'GHS 1,234,567.89', '−GHS 0.50']));
});

describe('runtime configuration', () => {
  afterEach(() => vi.unstubAllGlobals());
  const load = async (apiBaseUrl: unknown) => { vi.stubGlobal('fetch', () => Promise.resolve(new Response(JSON.stringify({ apiBaseUrl })))); const config = new RuntimeConfig(); await config.load(); return config.apiBaseUrl; };
  it('accepts HTTPS and localhost only', async () => {
    expect(await load('https://api.example.com/')).toBe('https://api.example.com');
    expect(await load('http://127.0.0.1:5080')).toBe('http://127.0.0.1:5080');
    await expect(load('http://api.example.com')).rejects.toThrow('HTTPS');
    await expect(load(5)).rejects.toThrow('Invalid');
  });
});
