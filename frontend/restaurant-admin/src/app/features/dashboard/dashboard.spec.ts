import { API, configure, render } from '../../testing';
import { Overview, Role } from '../../shared/models/models';
import { Chat } from '../customers/chat';
import { Reports } from '../reports/reports';
import { Events } from '../settings/events';
import { StaffPage } from '../settings/staff';
import { axisStep } from '../../shared/components/trend';
import { Dashboard } from './dashboard';
const overview = (more: Partial<Overview> = {}): Overview => ({ ordersToday: 12, awaitingPayment: 3, paymentsUnderReview: 2, inKitchen: 4, completedToday: 5, handoffsWaiting: 1, needsAttention: 0, revenueTodayMinor: 123450,
  recent: [{ orderId: 'o1', orderNumber: 'RST-1', from: 'AwaitingPayment', to: 'Paid', changedBy: 'Paystack', at: '2026-12-20T10:00:00Z' }], ...more });
describe('Dashboard', () => {
  const open = async (role: Role, data?: Overview) => { const http = configure([role]), view = await render(Dashboard), request = http.expectOne(`${API}/overview`); if (data) request.flush(data); else request.flush(null, { status: 503, statusText: 'Unavailable' }); view.update(); return view; };
  it('summarizes the day', async () => { const view = await open('Owner', overview()); for (const text of ['12', 'GHS 1,234.50', '1 customer is waiting for a person', 'RST-1']) expect(view.text()).toContain(text); expect(view.text()).not.toContain('a decision'); });
  it('hides money from roles without it', async () => expect((await open('Kitchen', overview({ revenueTodayMinor: null }))).text()).not.toContain('revenue'));
  it('reports a failure without inventing figures', async () => { const view = await open('Owner'); expect(view.element.querySelector('[role=alert]')!.textContent).toContain('could not be loaded'); expect(view.element.querySelector('.card')).toBeNull(); });
  it('compares with the days before and names the best seller', async () => {
    const http = configure(['Finance']), view = await render(Dashboard), days = (revenueMinor: number) => Array.from({ length: 7 }, (_, i) => ({ day: `2026-12-${10 + i}`, orders: 1, completed: 1, cancelled: 0, paymentsVerified: 1, paymentsFailed: 0, revenueMinor, refundedMinor: 0 }));
    const [now, before] = http.match(x => x.url === `${API}/reports`); http.expectOne(`${API}/overview`).flush(overview());
    now.flush({ days: days(1500), topItems: [{ name: 'Waakye', quantity: 9, totalMinor: 1 }] }); before.flush({ days: days(1000), topItems: [] }); view.update();
    expect(view.element.querySelector('.figure')!.textContent).toContain('GHS 105.00'); expect(view.element.querySelector('.delta')!.textContent).toBe('+50%'); expect(view.text()).toContain('Waakye leads with 9 sold'); expect(view.element.querySelectorAll('.bar')).toHaveLength(7);
    view.element.querySelector('.trend')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' })); view.update(); expect(view.element.querySelector('.tip')!.textContent).toContain('GHS 15.00');
    view.click('30 days'); expect(http.match(x => x.url === `${API}/reports`)).toHaveLength(2);
  });
  it('claims no growth when there is nothing to compare with', async () => {
    const http = configure(['Finance']), view = await render(Dashboard); http.expectOne(`${API}/overview`).flush(overview());
    for (const request of http.match(x => x.url === `${API}/reports`)) request.flush({ days: [], topItems: [] });
    view.update(); expect(view.element.querySelector('.delta')).toBeNull(); expect(view.text()).toContain('No verified payments in this period');
  });
  it('does not ask for reports a role may not see', async () => { const http = configure(['Kitchen']); await render(Dashboard); http.expectNone(x => x.url === `${API}/reports`); });
});
describe('Chart axis', () => { it.each([[0, 100], [3900, 1000], [41000, 20000]])('uses round steps for %i', (max, step) => expect(axisStep(max)).toBe(step)); });
describe('Reports', () => {
  it('adds up days and refuses a reversed period', async () => {
    const http = configure(['Finance']), view = await render(Reports), day = { day: '2026-12-19', orders: 2, completed: 1, cancelled: 0, paymentsVerified: 2, paymentsFailed: 1, revenueMinor: 1050, refundedMinor: 50 };
    http.expectOne(x => x.url === `${API}/reports`).flush({ from: '', to: '', testPayments: true, days: [day, { ...day, day: '2026-12-20' }], topItems: [], pendingReconciliation: 1, summary: '' }); view.update();
    expect(view.element.querySelector('.cards')!.textContent).toContain('GHS 21.00'); expect(view.text()).toContain('not real income'); expect(view.text()).toContain('1 payment issue needs reconciling');
    view.page.range.setValue({ from: '2026-12-20', to: '2026-12-01' }); view.click('Show report'); http.expectNone(x => x.url === `${API}/reports`); expect(view.text()).toContain('Choose a first day');
  });
});
describe('Events', () => {
  it('asks before sending an uncertain message again', async () => {
    const http = configure(['Manager']), view = await render(Events);
    http.expectOne(`${API}/internal/events`).flush([{ id: 'n1', source: 'notification', type: 'order.Paid', state: 'Uncertain', attempts: 1, error: null, createdAt: '2026-12-20T10:00:00Z' }]); view.update();
    view.click('Try again'); http.expectNone(`${API}/internal/events/n1/retry`); view.click('Yes, try again'); http.expectOne(`${API}/internal/events/n1/retry`).flush(null); http.expectOne(`${API}/internal/events`).flush([]); view.update(); expect(view.text()).toContain('Nothing needs attention');
  });
});
describe('StaffPage', () => {
  it('needs a role and a long password for a new account', async () => {
    const http = configure(['Owner']), view = await render(StaffPage); http.expectOne(`${API}/staff`).flush([]); view.update();
    view.type('[formcontrolname=displayName]', 'Kofi'); view.type('[type=email]', 'kofi@example.test'); view.type('[type=password]', 'short'); view.click('Save account');
    expect(view.text()).toContain('Choose at least one role.'); expect(view.text()).toContain('Use at least 12 characters.');
    view.type('[type=password]', 'a-much-longer-password'); view.page.toggle('Kitchen'); view.click('Save account');
    expect(http.expectOne({ method: 'POST', url: `${API}/staff` }).request.body).toEqual({ displayName: 'Kofi', email: 'kofi@example.test', password: 'a-much-longer-password', roles: ['Kitchen'] });
  });
});
describe('Chat', () => {
  it('lets staff reply only after taking over, and renders messages as plain text', async () => {
    const http = configure(['Support']), view = await render(Chat, { sessionId: 'c1', withStaff: false });
    http.expectOne(`${API}/conversations/session/c1/messages?limit=100`).flush([{ id: 'x', direction: 'Inbound', content: '<img src=x onerror=alert(1)>', intent: null, timestamp: '2026-12-20T10:00:00Z' }]); view.update();
    expect(view.element.querySelector('img')).toBeNull(); expect(view.element.querySelector('textarea')).toBeNull(); expect(view.button('Take over')).toBeDefined();
    view.fixture.componentRef.setInput('withStaff', true); view.update(); view.type('textarea', 'Hello'); const event = new Event('submit', { cancelable: true }); view.element.querySelector('form')!.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true); expect(http.expectOne(`${API}/conversations/session/c1/reply`).request.body).toEqual({ text: 'Hello' });
  });
});
