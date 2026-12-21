import { API, configure, page, render, review } from '../../testing';
import { Review } from '../../shared/models/models';
import { Payments } from './payments';
import { Reconciliation } from './reconciliation';
const open = async (shown: Review = review()) => {
  const http = configure(['Finance']), view = await render(Payments);
  http.expectOne(`${API}/payments/reviews?page=1&pageSize=20&decided=false`).flush(page([shown])); view.update(); view.click('Review');
  const decision = () => http.expectOne(`${API}/payments/reviews/r1/decision`);
  return { http, view, decision };
};
describe('payment review', () => {
  it('loads a receipt only on request and warns about a reused photo', async () => {
    const { view, http } = await open(review({ receipts: [{ ...review().receipts[0], duplicateImage: true }] }));
    expect(view.text()).toContain('Same photo used before'); expect(view.element.querySelector('img')).toBeNull();
    view.click('View receipt'); http.expectOne(`${API}/payments/evidence/e1/access`).flush({ url: 'https://images.example/short-lived', expiresAt: '2026-12-20T10:05:00Z' }); view.update();
    const image = view.element.querySelector('img')!; expect([image.src, image.getAttribute('referrerpolicy')]).toEqual(['https://images.example/short-lived', 'no-referrer']);
    image.dispatchEvent(new Event('error')); view.update(); expect(view.text()).toContain('expired');
    expect(JSON.stringify(sessionStorage)).not.toContain('short-lived');
  });
  it('approves only with a matching amount, a reference and a second confirmation', async () => {
    const { view, http, decision } = await open();
    view.click('Approve'); expect(view.text()).toContain('Enter the transaction reference');
    view.type('[formcontrolname=reference]', 'MTN-123'); view.type('[formcontrolname=amount]', '100'); view.click('Approve'); expect(view.text()).toContain('must match the order total');
    view.type('[formcontrolname=amount]', '110'); view.click('Approve'); http.expectNone(`${API}/payments/reviews/r1/decision`);
    view.click('Confirm approval'); expect(view.button('Confirm approval')?.getAttribute('aria-busy')).toBe('true'); const request = decision();
    expect(request.request.body).toEqual({ approved: true, notes: null, transactionReference: 'MTN-123', receivedAmountMinor: 11000, simulated: false });
    request.flush(review({ approved: true })); http.expectOne(`${API}/payments/reviews?page=1&pageSize=20&decided=false`).flush(page([])); view.update();
    expect(view.text()).toContain('payment approved'); expect(view.text()).toContain('No payments to review');
  });
  it('checks the fields again when they change before confirming', async () => {
    const { view, http } = await open();
    view.type('[formcontrolname=reference]', 'MTN-123'); view.type('[formcontrolname=amount]', '110'); view.click('Approve'); view.type('[formcontrolname=amount]', '1'); view.click('Confirm approval');
    http.expectNone(`${API}/payments/reviews/r1/decision`); expect(view.text()).toContain('must match the order total');
  });
  it('labels a simulated approval as such', async () => {
    const { view, decision } = await open(); view.element.querySelector<HTMLInputElement>('[formcontrolname=simulated]')!.click(); view.update(); view.click('Approve');
    expect(view.text()).toContain('Approve as a simulated payment?'); view.click('Confirm approval'); expect(decision().request.body).toMatchObject({ approved: true, simulated: true, transactionReference: null });
  });
  it('needs a reason to reject, and shows a conflict', async () => {
    const { view, decision } = await open(); view.click('Reject'); expect(view.text()).toContain('Say why the payment is rejected.');
    view.type('textarea', 'Wrong amount'); view.click('Reject'); view.click('Confirm rejection'); const request = decision(); expect(request.request.body).toMatchObject({ approved: false, notes: 'Wrong amount', simulated: false });
    request.flush({ error: 'This payment was already reviewed.' }, { status: 409, statusText: 'Conflict' }); view.update(); expect(view.text()).toContain('already reviewed');
  });
});
describe('Reconciliation', () => {
  it('closes a mismatch only with a note', async () => {
    const http = configure(['Finance']), view = await render(Reconciliation);
    http.expectOne(`${API}/payments/reconciliation`).flush([{ kind: 'Mismatch', paymentAttemptId: 'p1', transactionId: 't1', paymentReference: 'PAY-1', orderNumber: 'RST-1', orderStatus: 'AwaitingPayment', method: 'Paystack', amountMinor: 100, detail: 'Amount differs', since: '2026-12-20T10:00:00Z' }]); view.update();
    expect(view.text()).toContain('Does not match'); expect(view.button('Refund')).toBeUndefined(); view.click('Close with a note');
    const submit = () => { view.element.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true })); view.update(); };
    submit(); expect(view.text()).toContain('Write a short note'); view.type('form input', 'Returned in cash'); submit();
    expect(http.expectOne(`${API}/payments/reconciliation/t1/resolve`).request.body).toEqual({ note: 'Returned in cash' });
  });
});
