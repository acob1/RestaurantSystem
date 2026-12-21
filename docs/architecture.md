# Architecture and trust boundaries

The API makes every business decision. n8n carries messages, Groq suggests what a customer meant, and the dashboard shows and requests. All parts below exist in code; see [status](implementation-status.md) for what is deployed.

```mermaid
flowchart TD
  Customer[WhatsApp customer] --> Meta[Meta WhatsApp Cloud API]
  Meta -->|signed raw-body webhook| API[ASP.NET Core 10 API]
  Staff[Restaurant staff] --> Admin[Angular 22 static dashboard]
  Admin -->|HTTPS REST /api/v1| API
  API --> Application[Application use cases and DTOs]
  Application --> Domain[Pure C# domain rules]
  API --> Infra[Infrastructure adapters]
  Infra --> Business[(Neon business PostgreSQL)]
  Infra -->|authenticated receipt uploads| Cloudinary[Cloudinary]
  Infra -->|test initialization and verification| Paystack[Paystack Test API]
  Business -->|durable inbox and outbox| Dispatcher[Leased event dispatcher]
  Dispatcher -->|authenticated event| N8N[n8n Community Edition]
  N8N -->|restricted tool contracts| API
  N8N -->|conversation intent only| Groq[Groq or local Ollama]
  N8N --> Automation[(Separate Neon automation PostgreSQL)]
  Infra -->|trusted outbound messages| Meta
```

Domain has no external packages. Application references Domain; Infrastructure references Application and Domain; API composes Infrastructure and Application. EF entities never cross API boundaries. Angular uses typed DTOs and HTTP services, lazy routes, signals for local state, RxJS for polling, and Reactive Forms.

The server owns all prices, cart mutations, inventory, checkout totals, transitions, financial decisions, and authorization. A screenshot, OCR candidate, redirect, AI tool call, or n8n result cannot mark a payment verified.

## Hosting topology

```mermaid
flowchart LR
  Browser --> Static[Render static Angular site]
  Browser --> API[Render Docker API]
  API -->|TLS VerifyFull and pool max 10| NB[(Neon business database)]
  API -->|photos and private receipts| C[Cloudinary]
  API -->|messages| N[Render Docker n8n]
  N -->|TLS verified and pool 2| NA[(Neon automation database)]
```

API binds `0.0.0.0:$PORT` on Render; the Angular output is `dist/restaurant-admin/browser`. n8n uses PostgreSQL persistence and a stable encryption key, with no durable dependency on Render's ephemeral filesystem. Local automation uses a separate database container and volume. Render TLS terminates at the platform edge; forwarded-header trust must be configured explicitly before secure authentication/webhook URL generation in Phase 2/3.

Free services can sleep before a webhook reaches the API. Events already saved are recovered; a webhook never delivered depends on the sender trying again. Real customers need always-on hosting.

## One customer message

1. Meta calls the API. The signature is checked and the message stored before answering.
2. The API's worker sends it to workflow 03, which calls workflow 06.
3. 06 asks the API for context. If a person has the chat, it stops there.
4. Groq returns an intent and dish names. The API checks them against the menu, changes the cart or order, and writes the reply.
5. 03 sends the reply. A repeated message gets the stored answer and acts only once.

## One status change

Order, history, audit entry, stock and an outbox event are saved together. The worker turns the event into messages and delivers them through workflow 07 or 08. A refused message is retried; an uncertain one waits for staff, because WhatsApp cannot tell whether a repeat is a duplicate.

The worker runs in the API and wakes after every change. Workflow 09 also triggers it, for times when the API was asleep.
