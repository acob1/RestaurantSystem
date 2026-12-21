# Production gate: not authorized

Removing the test-only payment guard is a separate, reviewed code change. Nothing switches to live by itself.

- [ ] Always-on API and n8n; schedules confirmed running.
- [ ] The test deployment has run real WhatsApp, Groq, Paystack test and Cloudinary exchanges without open problems.
- [ ] WhatsApp production account, and approved message templates for updates after 24 hours.
- [ ] The test-number allowlist in the API and workflows 03, 07, 08 and 10 replaced by a reviewed production design.
- [ ] Paystack live activation, explicit authorization, separate credentials.
- [ ] Staff trained to reconcile payments and to check the real account before approving.
- [ ] Simulated approval removed or disabled.
- [ ] Separate production Neon project, reviewed rights, and a backup actually restored.
- [ ] Monitoring, alerts and someone responsible for incidents.
- [ ] Security review, load test, dependency updates, multi-factor sign-in for owners.
- [ ] Published privacy and retention policy; refund and cancellation terms.
- [ ] Staff roles reviewed; unused accounts deactivated.
