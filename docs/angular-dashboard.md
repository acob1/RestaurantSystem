# Dashboard

Angular 22, in `frontend/restaurant-admin`. Pages load on demand; data comes only from the API.

| Page | Roles | What it does |
| --- | --- | --- |
| Overview | all | today's figures, what needs attention, recent orders; revenue trend and top dishes for Owner, Manager, Finance |
| Orders | all | search, filter, details, history; next step and cancel by role; refund for Owner and Finance |
| Kitchen | Owner, Manager, Kitchen | paid orders by step |
| Payment review | Owner, Finance | receipts, approval, rejection, reconciliation, refunds |
| Waiting for staff, Customers | Owner, Manager, Support | chats, replies, customer details |
| Menu | Owner, Manager; Kitchen for availability | dishes, photos, sizes, extras, stock, categories, promotions |
| Reports | Owner, Manager, Finance | daily figures and best sellers |
| Failed events | Owner, Manager | messages that need a decision |
| Settings | Owner, Manager | profile, hours, delivery, pause orders; payment details for Owner |
| Staff, Audit log | Owner | accounts, roles, who changed what |

Colours, spacing and component styles are in `src/styles.css`. The Geist font (open licence) is bundled, so nothing loads from another site. Icons are in `shared/components/icon.ts`.

Useful to know in the code:

- `core/services/live.ts` loads and polls. It pauses in hidden tabs and never starts a second request while one is running, so a sleeping server is not flooded.
- `core/auth/auth.ts` copies the API's role rules for display only.
- A form with a single `[formControl]` needs `(submit)="$event.preventDefault(); …"`. `(ngSubmit)` works only with `[formGroup]`.
- `public/config.json` holds only the public API address, written by `scripts/write-config.mjs` on Render.
