# Deployment

A test environment only. Free services sleep and must not take real orders.

The API and workflow 06 change together: between steps 4 and 6 WhatsApp replies will not work.

> The currently hosted API has no sign-in on its admin endpoints. Suspend `restaurant-api-test` in Render until you reach step 4.

## Update the existing environment

**1. Merge.** Push the branch, open a pull request, wait for all checks, merge to `main`.

**2. Database (Neon SQL Editor, project restaurant-business-dev, database `restaurant_business_dev`).** Create a Neon branch as a backup, then run as the owner:
1. `database/scripts/restaurant-business-dev.sql`
2. `database/scripts/create-restaurant-api-test-role.sql`, only if the role does not exist yet
3. `database/scripts/grant-restaurant-api-access.sql`

Run 1 and 3 again after every release that adds a migration.

**3. Settings (Render, service `restaurant-api-test`).** Keep the existing values and add:

| Setting | Value |
| --- | --- |
| `Automation__SharedSecret` | new random secret, for example from `openssl rand -hex 32` |
| `Automation__NotificationsUrl` | `https://restaurant-n8n-5i1u.onrender.com/webhook/restaurant-dev/order-notification` |
| `Automation__StaffAlertsUrl` | `https://restaurant-n8n-5i1u.onrender.com/webhook/restaurant-dev/staff-alert` |
| `Paystack__SecretKey` | your `sk_test_…` key |
| `Cloudinary__CloudName`, `__ApiKey`, `__ApiSecret` | from Cloudinary |
| `Meta__AccessToken`, `Meta__GraphVersion` | as in n8n; needed to download receipt photos |
| `Cors__Origins__0` | the dashboard's address, without a trailing slash |
| `Proxy__TrustForwardedHeaders` | `true` |

**4. Deploy the API** and check `/health/ready`.

**5. Create the owner** from your computer, once, with the pooled Neon connection string in your environment:

```sh
export ASPNETCORE_ENVIRONMENT=Staging Payments__AllowLivePayments=false Paystack__Mode=Test
export ConnectionStrings__DefaultConnection='…;SSL Mode=VerifyFull'
read -r OWNER_EMAIL; read -r OWNER_NAME; read -rs OWNER_PASSWORD; export OWNER_EMAIL OWNER_NAME OWNER_PASSWORD
dotnet run --project backend/src/Restaurant.API --no-launch-profile -- --create-owner
```

The password prompt shows nothing, so a typing slip is easy. If the owner cannot sign in, set a new password the same way: `read -r OWNER_EMAIL; read -rs OWNER_PASSWORD; export OWNER_EMAIL OWNER_PASSWORD`, then run with `-- --reset-owner-password`.

**6. Update n8n:** [n8n guide](n8n-setup.md).

**7. Dashboard.** Create a Render Static Site: root `frontend/restaurant-admin`, build `npm ci && node scripts/write-config.mjs && npm run build`, publish `dist/restaurant-admin/browser`, `NODE_VERSION=24.15.0`, `PUBLIC_API_BASE_URL` = the API address. Add a rewrite from `/*` to `/index.html` and the headers listed in `infrastructure/render/render.yaml`.

**8. First use.** Sign in, set opening hours, pickup address and made-up payment details in Settings. The restaurant takes no orders outside its opening hours.

**9. Paystack.** Set the test webhook to `https://YOUR-API/api/v1/webhooks/paystack`.

A brand-new environment can instead use the Blueprint `infrastructure/render/render.yaml`, which defines all three services.

## Check cold starts

1. Place a test order and let both services sleep.
2. Wake only the API and approve the payment in the dashboard.
3. Wake n8n. Within a minute the customer message arrives once, and Failed events is empty.

This works because messages are saved with the order change. A webhook that times out before reaching the API depends on Meta or Paystack sending it again; always-on hosting is required for real customers.

## Going back

Redeploy the previous commit in Render and restore the Neon branch. The old API cannot use the new workflows.
