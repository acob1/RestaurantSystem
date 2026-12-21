# API

Base path `/api/v1`. OpenAPI is at `/openapi/v1.json` in development. Money is integer pesewas (`…Minor`). Lists take `page` and `pageSize` (1–100).

## Signing in

- **Staff** send `Authorization: Bearer <token>` from `POST /auth/login`. Tokens last 8 hours, are stored only as hashes, and stop working on sign-out or when the account's password, roles or status change.
- **n8n** sends `X-Restaurant-Service-Token`, equal to `Automation__SharedSecret`. It can act for customers but can never approve payments, change order status, read chats or change settings.

An endpoint without a declared permission is owner-only. A test lists every public endpoint and fails if another appears.

| Area | Who | Endpoints |
| --- | --- | --- |
| Public | anyone | `/health/live`, `/health/ready`, `GET /system/status`, `GET /restaurant`, `GET /menu/categories`, `GET /menu/items[/{id}]`, `POST /auth/login`, signed `/webhooks/whatsapp` and `/webhooks/paystack` |
| Account | all staff | `GET /auth/me`, `POST /auth/logout`, `POST /auth/password`, `GET /overview` (revenue only for Owner, Manager, Finance) |
| Orders | all staff, n8n | `GET /orders?status=A,B&search=`, `/orders/{id}`, `/orders/number/{number}`, `/orders/{id}/history`, `/orders/{id}/payments` |
| Kitchen steps | Owner, Manager, Kitchen | `PATCH /orders/{id}/status` (Accepted, Preparing, Ready, OutForDelivery, Completed only) |
| Cancel | Owner, Manager, Support | `POST /orders/{id}/cancel` |
| Ordering | n8n, Owner, Manager, Support | `/customers/{id}/cart…`, `POST /customers/{id}/checkout`, `GET /customers/{id}/orders`, `POST /payments/initialize`, `/payments/{id}`, `/payments/{id}/check`, `/payments/evidence`, `/payments/details` |
| Payment review | Owner, Finance | `/payments/reviews…`, `POST /payments/reviews/{id}/decision`, `GET /payments/evidence/{id}/access`, `DELETE /payments/evidence/{id}`, `/payments/{id}/transactions`, `/payments/{id}/refund`, `/payments/reconciliation…` |
| Customers and chats | Owner, Manager, Support | `/customers…`, `/customers/{id}/conversation`, `/conversations/handoffs`, `/conversations/session/{id}/{messages,handoff,reply,resolve}`. `POST /conversations/session` is also open to n8n |
| Menu | Owner, Manager | categories, items, images, promotions. Kitchen can also list items and switch availability |
| Settings | Owner, Manager | `GET`/`PUT /settings`; only Owner: `PUT /settings/payment-details` |
| Staff and audit | Owner | `/staff`, `/audit` |
| Reports | Owner, Manager, Finance, n8n | `GET /reports?from=&to=` |
| Events | Owner, Manager | `GET /internal/events`, `POST /internal/events/{id}/retry`. n8n can list, and run `POST /internal/maintenance` |
| Assistant | n8n only | `POST /assistant/context`, `POST /assistant/turn` |

The paths refine the brief's starting contract: carts belong to a customer, and one `decision` endpoint replaces separate approve and reject.

## Errors

Problem details with an `error` sentence: 400 rule or validation, 401 not signed in, 403 wrong role, 404 missing, 409 conflict, 429 too many requests, 500 unexpected (no internal detail).

## Order and payment rules

- `AwaitingConfirmation → AwaitingPayment → (PaymentUnderReview) → Paid → Accepted → Preparing → Ready → (OutForDelivery) → Completed`. Orders can also be cancelled, expire or be refunded.
- Only payment code sets Paid, PaymentUnderReview and Refunded.
- Checkout re-checks prices, availability, stock and opening hours in one transaction. Order numbers come from a daily database counter.
- Every status change writes history, an audit entry and a notification event in the same transaction.

## First owner

```sh
OWNER_EMAIL=… OWNER_NAME=… OWNER_PASSWORD=… dotnet run --project backend/src/Restaurant.API -- --create-owner
```

It refuses when an active owner exists. Passwords need at least 12 characters.

If the only owner forgets the password or is locked out, run the same way with `OWNER_EMAIL`, `OWNER_PASSWORD` and `--reset-owner-password`. It works only for an active owner, clears the lockout, signs out every session of that owner and writes an audit entry.
