# Accra Kitchen · WhatsApp restaurant platform

Customers order through WhatsApp; staff run the restaurant from a web dashboard. .NET 10 API, Angular 22 dashboard, n8n, PostgreSQL.

**Test mode only.** Live payments are blocked in code, and free hosting is not suitable for real orders. The code is ahead of the hosted services: see [status](docs/implementation-status.md) and [how to deploy](docs/render-deployment.md).

## Run locally

Requirements: .NET SDK 10.0.100 or newer 10.0 feature band, Node **24.15.0**, npm, Docker. `global.json` selects .NET 10. Workspace runtimes, if present, can be enabled with `source scripts/dev-env.sh`.

```sh
# From repository root. Compose requires a stable local encryption key even without n8n.
export N8N_ENCRYPTION_KEY=local-development-key-never-use-hosted
docker compose -f infrastructure/docker/docker-compose.yml up -d business-db
dotnet restore backend/Restaurant.slnx
dotnet run --project backend/src/Restaurant.API -- --migrate --seed
# Once: create your sign-in. Use your own values; the password needs 12 or more characters.
OWNER_EMAIL=you@example.com OWNER_NAME="Your name" OWNER_PASSWORD='choose-a-password' dotnet run --project backend/src/Restaurant.API -- --create-owner
dotnet run --project backend/src/Restaurant.API
```


In another terminal:

```sh
cd frontend/restaurant-admin
npm ci
npm start
```

Open http://localhost:4200 and sign in. Set the opening hours under Settings first: no orders are taken while closed. The API listens on http://localhost:5080; Angular proxies `/api` and `/health`. `/health/live` checks the process; `/health/ready` queries the migrated database. Development OpenAPI is `/openapi/v1.json`.

The seed creates an example Ghanaian menu with test prices. No account or third-party credential is needed for local PostgreSQL development. To use Neon, follow [database setup](docs/database.md) and override `ConnectionStrings__DefaultConnection` in the API process. Never put it in Angular.

## Test

Docker must be running. Tests create and remove their own databases and contact no outside service.

```sh
dotnet test backend/Restaurant.slnx
node --test automation/tests/*.test.mjs
node automation/scripts/platform-integration-test.mjs   # WhatsApp message to reply, through real containers
cd frontend/restaurant-admin
npm run test:coverage
npm run build
npx playwright install chromium && npm run e2e          # real API and database, desktop and mobile
npm run e2e -- --serve                                  # only start the test API, on port 5090
```

To reset a local test database: `dotnet run --project backend/src/Restaurant.API -- --migrate --reset-test-database --seed`. It works only in development, on localhost, for a database whose name ends in `_test`. Results: [testing](docs/testing.md).

## Containers

```sh
export N8N_ENCRYPTION_KEY=local-development-key-never-use-hosted
docker compose -f infrastructure/docker/docker-compose.yml build api
docker compose -f infrastructure/docker/docker-compose.yml run --rm api --migrate --seed
docker compose -f infrastructure/docker/docker-compose.yml up -d api
# Optional n8n.
docker compose -f infrastructure/docker/docker-compose.yml --profile automation up -d n8n
```

No automatic startup migrations run in the web server. Run the one-shot migration command first. Avoid concurrent migration executions. Do not use development seeds on staging/production.

## Repository

```text
backend/
  Restaurant.slnx
  src/Restaurant.Domain/          domain entities and rules
  src/Restaurant.Application/     DTOs and query contracts
  src/Restaurant.Infrastructure/  EF Core, PostgreSQL, canonical Migrations/
  src/Restaurant.API/             endpoints, health, errors, rate limits, OpenAPI
  tests/Restaurant.UnitTests/
  tests/Restaurant.IntegrationTests/
  Dockerfile
frontend/restaurant-admin/        standalone Angular features, Vitest, Playwright
automation/                      n8n image, workflows, their builders and tests
infrastructure/docker/           local Compose
infrastructure/render/           three-service Render Blueprint
database/                        seed instructions and operational scripts
tests/                           cross-service fixtures
docs/                            architecture, setup, security, phase acceptance
.github/workflows/ci.yml          build, unit, PostgreSQL integration, E2E, images
```

Guides: [architecture](docs/architecture.md) · [API](docs/backend-api.md) · [dashboard](docs/angular-dashboard.md) · [payments](docs/paystack.md) · [images](docs/cloudinary.md) · [workflows](docs/n8n-workflows.md) · [n8n setup](docs/n8n-setup.md) · [database](docs/database.md) · [security](docs/security.md) · [deployment](docs/render-deployment.md) · [installation problems](docs/installation.md) · [versions](docs/dependencies.md) · [production gate](docs/production-checklist.md)

The `automation-milestone-*` and `phase-1` files are records of earlier checkpoints.
