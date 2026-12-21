import { HttpTestingController } from '@angular/common/http/testing';
import { API, configure, order, page, render } from '../../testing';
import { Fulfillment, Order, OrderStatus, OrderSummary, Payment, Role } from '../../shared/models/models';
import { Kitchen } from '../kitchen/kitchen';
import { OrderDetail } from './order-detail';
import { Orders } from './orders';
import { nextStep } from './progress';
const summary = (more: Partial<OrderSummary> = {}): OrderSummary => ({ id: 'o1', orderNumber: 'RST-20261220-0001', status: 'Paid', totalMinor: 11000, createdAt: '2026-12-20T10:00:00Z', itemCount: 2, fulfillment: 'Pickup', customer: 'Kojo', ...more });
const list = (http: HttpTestingController) => http.expectOne(x => x.url === `${API}/orders`);

describe('Orders', () => {
  it('lists orders, filters by status and shows an empty result', async () => {
    vi.useFakeTimers();
    const http = configure(['Manager']), view = await render(Orders);
    expect(view.element.querySelector('[role=status]')!.textContent).toContain('Loading');
    list(http).flush(page([summary()])); view.update();
    expect(view.text()).toContain('RST-20261220-0001'); expect(view.text()).toContain('GHS 110.00');
    view.page.filters.controls.status.setValue('Completed'); view.page.filters.controls.search.setValue('kojo'); vi.advanceTimersByTime(300);
    const request = list(http);
    expect([request.request.params.get('status'), request.request.params.get('search'), request.request.params.get('page')]).toEqual(['Completed', 'kojo', '1']);
    request.flush(page([])); view.update(); expect(view.text()).toContain('No orders found');
    view.fixture.destroy(); vi.useRealTimers();
  });
});

describe('next kitchen step', () => {
  it.each<[OrderStatus, Fulfillment, OrderStatus | undefined]>([['Paid', 'Pickup', 'Accepted'], ['Preparing', 'Delivery', 'Ready'], ['Ready', 'Pickup', 'Completed'], ['Ready', 'Delivery', 'OutForDelivery'], ['OutForDelivery', 'Delivery', 'Completed'],
    ['AwaitingPayment', 'Pickup', undefined], ['PaymentUnderReview', 'Pickup', undefined], ['Completed', 'Pickup', undefined], ['Cancelled', 'Pickup', undefined]])('%s %s leads to %s', (status, fulfillment, to) => expect(nextStep({ status, fulfillment })?.to).toBe(to));
});

describe('OrderDetail', () => {
  const open = async (role: Role, shown: Order, payments: Payment[] = []) => {
    const http = configure([role]), view = await render(OrderDetail, { id: 'o1' });
    const load = (x: Order) => { http.expectOne(`${API}/orders/o1`).flush(x); http.expectOne(`${API}/orders/o1/history`).flush([{ from: 'AwaitingPayment', to: 'Paid', reason: null, changedBy: 'Paystack', changedAt: '2026-12-20T10:05:00Z' }]); http.expectOne(`${API}/orders/o1/payments`).flush(payments); view.update(); };
    load(shown);
    return { http, view, load };
  };
  it('shows items, instructions, totals and history', async () => {
    const { view } = await open('Support', order({ discountMinor: 1000, promotionName: 'Opening week', totalMinor: 10000 }));
    for (const text of ['Jollof', 'Extra pepper', 'Opening week', 'GHS 100.00', 'Paystack']) expect(view.text()).toContain(text);
    expect(view.button('Accept order')).toBeUndefined();
  });
  it('moves an order one step and reports a refused change', async () => {
    const { view, http } = await open('Kitchen', order());
    view.click('Accept order'); const request = http.expectOne(`${API}/orders/o1/status`); expect(request.request.body).toEqual({ status: 'Accepted' });
    request.flush({ error: 'Cannot transition from Cancelled to Accepted.' }, { status: 400, statusText: 'Bad Request' }); view.update();
    expect(view.element.querySelector('[role=alert]')!.textContent).toContain('Cannot transition'); expect(view.button('Cancel order')).toBeUndefined();
  });
  it('needs a reason to cancel and warns about paid orders', async () => {
    const { view, http, load } = await open('Manager', order());
    view.click('Cancel order'); expect(view.text()).toContain('Finance must refund it');
    const form = view.element.querySelector('form')!, submit = () => { const event = new Event('submit', { cancelable: true }); form.dispatchEvent(event); view.update(); return event.defaultPrevented; };
    expect(submit()).toBe(true); expect(view.text()).toContain('Give a reason.');
    view.type('form input', 'Kitchen closed'); submit();
    const request = http.expectOne(`${API}/orders/o1/cancel`); expect(request.request.body).toEqual({ reason: 'Kitchen closed' }); request.flush(order({ status: 'Cancelled' }));
    load(order({ status: 'Cancelled' })); expect(view.button('Cancel order')).toBeUndefined(); expect(view.button('Accept order')).toBeUndefined();
  });
  const paid: Payment = { id: 'p1', orderId: 'o1', reference: 'PAY-1', method: 'MoMo', status: 'Verified', amountMinor: 11000, currency: 'GHS', checkoutUrl: null, createdAt: '2026-12-20T10:00:00Z', expiresAt: null, verifiedAt: '2026-12-20T10:05:00Z' };
  it('offers refunds to finance only, with evidence or an explicit simulation', async () => {
    expect((await open('Manager', order(), [paid])).view.button('Refund')).toBeUndefined();
    const { TestBed } = await import('@angular/core/testing'); TestBed.resetTestingModule();
    const { view, http } = await open('Finance', order(), [paid]);
    view.click('Refund'); view.type('[formcontrolname=reason]', 'Sold out'); view.click('Confirm refund');
    expect(view.text()).toContain('Enter the transaction reference, or mark this as simulated.');
    view.type('[formcontrolname=reference]', 'MTN-77'); view.click('Confirm refund');
    expect(http.expectOne(`${API}/payments/p1/refund`).request.body).toEqual({ reason: 'Sold out', transactionReference: 'MTN-77', simulated: false });
  });
});

describe('Kitchen', () => {
  it('sorts orders into columns and advances one', async () => {
    const http = configure(['Kitchen']), view = await render(Kitchen);
    const request = list(http); expect(request.request.params.get('status')).toBe('Paid,Accepted,Preparing,Ready,OutForDelivery');
    request.flush(page([summary(), summary({ id: 'o2', orderNumber: 'RST-20261220-0002', status: 'Ready', fulfillment: 'Delivery' })]));
    http.expectOne(`${API}/orders/o1`).flush(order()); http.expectOne(`${API}/orders/o2`).flush(order({ id: 'o2', status: 'Ready' })); view.update();
    expect(view.element.querySelector('[aria-label=New]')!.textContent).toContain('2 ×');
    expect(view.element.querySelector('[aria-label=Ready]')!.textContent).toContain('Send out for delivery');
    view.click('Accept order RST-20261220-0001');
    expect(view.button('Accept order RST-20261220-0001')?.getAttribute('aria-busy')).toBe('true');
    expect(view.button('Send out for delivery RST-20261220-0002')?.getAttribute('aria-busy')).toBeFalsy();
    http.expectOne(`${API}/orders/o1/status`).flush(order({ status: 'Accepted' }));
    list(http).flush(page([summary({ status: 'Accepted' })])); http.expectNone(`${API}/orders/o1`); view.update();
    expect(view.element.querySelector('[aria-label=Accepted]')!.textContent).toContain('RST-20261220-0001');
  });
});
