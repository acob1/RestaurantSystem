# Workflows

n8n moves messages; the API makes every decision. All files import inactive and store no execution data.

| File | Brief's workflow | Job |
| --- | --- | --- |
| `01-development-inbox` | none | first checkpoint. Do not reimport |
| `02-ai-conversation` | none | mock conversation. Do not reimport |
| `03-meta-test-bridge` | 01 incoming messages | API → 06 → WhatsApp test number |
| `04-cart-operations`, `05-checkout` | 04, 05 | direct test access to cart and checkout; not used by the chat |
| `06-ai-integrated` | 02 conversation, 03 menu, 04 cart, 05 checkout, 06 Paystack link, 11 tracking, 12 handoff | classify with Groq, let the API act and answer |
| `07-order-notifications` | 07 payment notices, 11 tracking | deliver customer messages |
| `08-staff-alerts` | 09 review, 10 kitchen, 12 handoff | alert one staff number, without customer details |
| `09-event-recovery` | 13 recovery | every 15 minutes, `POST /internal/maintenance` |
| `10-daily-report` | 14 reporting | 21:30 Accra time |

The brief's workflow 08 (receipts) runs in the API, because n8n must not handle payment evidence.

Edit 03 in `automation/scripts/build-meta-workflow.mjs` and 06 to 10 in `build-platform-workflows.mjs`, then run `npm run build:meta` or `build:platform` in `automation/`. Tests fail if a file and its builder differ.

## Contracts

- **06** receives `{whatsAppId, messageId, text}` and returns `{ok, silent, reply, intent}`. `silent` means a person has the chat. If Groq fails, keywords still handle menu, order status, payment checks, cart, hours and asking for a person.
- **07 and 08** receive `{deliveryId, topic, to, text}` and return the same `deliveryId` with a `result`: `sent`, `refused` (safe to retry), `invalid`, or `unknown`. An unknown result is never repeated automatically; staff decide under **Failed events**.

## Limits

- WhatsApp allows free-form messages only within 24 hours of the customer's last message. Later notifications are skipped. Production needs approved templates.
- Schedules in 09 and 10 do not run while a free n8n service sleeps.

Setup: [n8n guide](n8n-setup.md).
