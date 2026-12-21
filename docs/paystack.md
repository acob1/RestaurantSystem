# Payments

## Paystack (test mode only)

1. `POST /payments/initialize` creates a unique reference and a checkout link for the order's stored total.
2. Paystack calls `POST /webhooks/paystack`. The API checks the signature over the raw body and stores the event before answering.
3. The API asks Paystack for the transaction and compares status, amount, currency, reference and test environment. Only then are payment, order and stock updated, in one transaction.
4. Anything that does not fit (wrong amount, paid twice, paid after expiry or cancellation) goes to **Payment review → Reconciliation**.

Returning from the checkout page never confirms a payment. Missed webhooks are found by the maintenance run, or when the customer says they have paid.

Set `Paystack__SecretKey=sk_test_…`, and in Paystack's test settings the webhook address `https://YOUR-API/api/v1/webhooks/paystack`. `Paystack__WebhookSecret` is needed only for the newer timestamped signature. Customers have no email address, so set `Paystack__CustomerEmail` if Paystack rejects the placeholder `@example.com` address.

## Mobile Money and bank transfer

Enter made-up details in Settings while testing. The customer sends a photo; it waits for Finance, who either enters the transfer reference and exact amount seen in the restaurant's account, or marks a simulated approval. A photo alone never approves anything, and a transfer reference can be used only once.

## Refunds

Started from an order or reconciliation by Owner or Finance. Paystack refunds are recorded before Paystack is called, so a lost answer is looked up instead of refunding twice. Manual refunds need the reference of the money sent back, or a simulated mark.
