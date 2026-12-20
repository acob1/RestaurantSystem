# Implementation status

Updated 2026-12-20. "Built" means the code exists and its automated tests ran locally ([evidence](testing.md)). It does not mean it is deployed: the hosted API and workflows still run older versions until [deployment](render-deployment.md) is done.

| Phase | Status |
| --- | --- |
| 1 Setup | Built. |
| 2 Backend foundation | Built: staff accounts, five roles, revocable sessions, audit log, rate limits, OpenAPI in development. |
| 3 n8n and webhooks | Built: signed webhooks stored before processing, outbox, retries, dead-letter list, recovery schedule. |
| 4 WhatsApp and AI | Built: Groq suggests an intent, the API decides and answers. Never run with real Groq in this version. |
| 5 Menu and cart | Built: categories, dishes, photos, sizes, extras, allergens, stock, promotions, opening hours, delivery fee, checkout. |
| 6 Payments | Built for test mode: Paystack, signed webhooks, verification, refunds, reconciliation, manual receipts, staff approval. Never run against real Paystack or Cloudinary. |
| 7 Dashboard | Built: all screens listed in [the dashboard guide](angular-dashboard.md). |
| 8 Automation and tracking | Built: workflows 07 to 10. |
| 9 Tests | Built: unit, PostgreSQL integration, Angular, browser and full-chain tests. Cold-start and load tests on Render have not been done. |
| 10 Production | Not started and not authorized. Live payments are blocked in code. See [the gate](production-checklist.md). |

## Left out on purpose

- **OCR of receipts.** No free engine fits the free hosting limits. Staff read the photo; the database fields for candidates exist.
- **SignalR.** The dashboard polls, as the brief allows on free hosting.
- **Fourteen separate workflow files.** One conversation workflow covers several of them: see [the mapping](n8n-workflows.md).
