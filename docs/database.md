# PostgreSQL and Neon

The canonical EF migration location is `backend/src/Restaurant.Infrastructure/Migrations`. Do not duplicate migrations under root `database/`. n8n manages its own internal schema. Do not run business migrations against the automation database.

## Provision development databases

In your Neon account, create `restaurant-business-dev` and `restaurant-automation-dev` projects if free limits permit, or separate databases/roles in one project. Separate roles must not be able to access the other application's database. Keep staging and production in separate projects/branches and credentials. Create database-owner/migrator credentials separate from least-privilege runtime credentials.

For application queries, use the supplied pooled hostname; for EF migrations use the direct hostname. Npgsql requires a semicolon connection string, not a `postgres://` URI:

```sh
export ConnectionStrings__DefaultConnection='Host=ep-REPLACE.REGION.aws.neon.tech;Database=restaurant_business_dev;Username=REPLACE;Password=REPLACE;SSL Mode=VerifyFull;Maximum Pool Size=10'
ASPNETCORE_ENVIRONMENT=Staging dotnet run --project backend/src/Restaurant.API --no-launch-profile -- --migrate
# Switch to the pooled hostname and least-privilege runtime role before serving requests.
ASPNETCORE_ENVIRONMENT=Staging dotnet run --project backend/src/Restaurant.API --no-launch-profile --urls http://localhost:5080
curl --fail http://localhost:5080/health/ready
```

Use a secret manager or environment injection instead of shell history for real passwords. Hosted configuration refuses SSL modes other than VerifyFull. No certificate-validation bypass is used. The local-only default uses SSL Disable for Docker on loopback. Pool maximum is clamped to 10 and commands/timeouts are bounded.

## Roles

Migrations run as the database owner. The API uses `restaurant_api_test`, whose rights are set by `database/scripts/grant-restaurant-api-access.sql`: no schema changes, no edits to the audit log or order history, no deletion of orders or payments. The integration tests run under these rights, and the script fails if a new table was forgotten.

## Tables

| Area | Tables | Main protections |
| --- | --- | --- |
| Staff | StaffUsers, Roles, StaffUserRoles, StaffSessions, AuditLogs | unique email; only hashes of tokens; audit is append-only |
| Restaurant | Restaurants, RestaurantSettings, OrderNumberCounters | opening hours as JSON; one counter row per day |
| Menu | MenuCategories, MenuItems, MenuVariants, MenuAddons, Promotions, MediaAssets | positive prices; dishes are archived, never deleted |
| Customers | Customers, CustomerAddresses, ConversationSessions, ConversationMessages | unique WhatsApp id and message id |
| Orders | Carts, CartItems, Orders, OrderItems, OrderStatusHistories, InventoryReservations | unique order number; name and price copied at checkout |
| Payments | PaymentAttempts, PaymentTransactions, PaymentEvidences, PaymentReviews | unique references; a provider transaction counts once |
| Events | MetaWebhookEvents, WebhookEvents, OutboxEvents, NotificationDeliveries | unique event ids, leases, retry times |

Changes to one order always lock that order first, so staff, webhooks and expiry cannot conflict.

## Changing the schema

```sh
cd backend && dotnet tool restore
dotnet ef migrations add Name --project src/Restaurant.Infrastructure --startup-project src/Restaurant.API
dotnet ef migrations script --idempotent --project src/Restaurant.Infrastructure --startup-project src/Restaurant.API
```

Paste the script output below the guard in `database/scripts/restaurant-business-dev.sql`, add new tables to the grants script, and extend `UpgradeTests`, which upgrades a database that already holds orders.

Backups: use isolated `pg_dump` with a direct verified TLS connection, store encrypted off-platform, and restore into an isolated database. Verify row counts, migration history, and reconciliation invariants before accepting a backup. Neon free retention is not a substitute for a tested recovery procedure.

References: [Neon connections](https://neon.com/docs/connect/connect-from-any-app), [Npgsql EF provider](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/10.0.3).
