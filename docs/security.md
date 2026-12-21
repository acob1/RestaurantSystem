# Security

## In place

- **Access:** roles enforced by the API on every endpoint; the dashboard only hides what a role cannot use. Login is rate limited and accounts lock after repeated failures.
- **Sessions:** random tokens in a request header, not cookies, so other sites cannot forge requests. The dashboard keeps the token in `sessionStorage`, which ends with the browser tab. A script injected into the page could read it, so the hosted dashboard sends a strict Content-Security-Policy and renders all customer text as plain text.
- **Payments:** the API will not start with live mode, `AllowLivePayments=true` or an `sk_live_` key. A payment becomes verified only after Paystack confirms it directly, or a Finance or Owner user confirms it with a transfer reference and exact amount, or with an explicit simulated approval.
- **Webhooks:** signatures checked over the raw body in constant time; duplicates stored once.
- **Receipts:** size and file-signature checks, private Cloudinary delivery, short-lived links for finance staff only, duplicate-photo warning, deletion after 90 days.
- **AI:** Groq can only suggest one of a fixed list of intents. The API matches dishes, sets prices and writes answers. Invented prices, links or payment claims are dropped.
- **Database:** verified TLS, and a runtime role that cannot change the schema, edit the audit log or delete financial records. The integration tests run under that role.
- **Retention:** chats 180 days, handled events 30 days, receipts 90 days, all configurable.
- **Logs** hold ids and failure types, not messages, phone numbers or secrets.

## Not done

Penetration and load testing, multi-factor sign-in, backup restore drill, monitoring and alerts, a published privacy policy, and a person responsible for incidents. These block production.

## If a secret leaks

Replace it at the provider, update Render or n8n, restart the service, and check the audit log. `Automation__SharedSecret` and `Automation__MetaBridgeToken` must be changed in Render and in the matching n8n credential together.
