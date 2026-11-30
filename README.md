# Storefront — a promotions storefront with ordering over WhatsApp

<div align="center">

![.NET](https://img.shields.io/badge/.NET-9-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Vue.js](https://img.shields.io/badge/Vue.js-3-42B883?style=for-the-badge&logo=vue.js&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=for-the-badge&logo=typescript&logoColor=white)
![MySQL](https://img.shields.io/badge/MySQL-8-4479A1?style=for-the-badge&logo=mysql&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-7-DC382D?style=for-the-badge&logo=redis&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-2496ED?style=for-the-badge&logo=docker&logoColor=white)

</div>

A configurable online storefront for shops that want to show the products they
have on promotion and take the order over WhatsApp — with no online payment and
**no customer personal data stored on the server**.

It runs in production at a pharmacy in Brazil. Nothing in the code is specific to
that pharmacy: name, colours, logo, address, contact details, currency, language,
delivery fee, cities served, opening hours and which fields the checkout asks for
are all data, edited from an admin screen.

> **Scope, by the project owner's decision:** there is no online payment and no
> storage of sensitive customer data. Those two constraints shaped the
> architecture; they are not omissions.

> **Portfolio demo:** this repository also runs as a self-contained public demo —
> EF Core InMemory instead of MySQL, a seeded fictional shop, periodic resets.
> `docker compose -f docker-compose.demo.yml up -d --build`, then open
> http://localhost:8190. See [README_DEMO.md](README_DEMO.md).

---

## What it does

**Storefront (public, no sign-in)**

- Promotions grid with infinite scroll, updated in real time over SignalR
- Search by name, filter by category and price range, five sort orders
- Cart kept in the browser, with pickup or delivery according to the shop's rules
- Checkout that composes the WhatsApp message with the order
- Contact page with a map, opening hours and an "open/closed now" state computed
  in the shop's time zone, taking the public holidays of the shop's country into
  account
- schema.org `Product`/`Offer` structured data, `robots.txt`, `sitemap.xml`,
  PWA manifest
- Portuguese (pt-BR) and English (en-NZ), with currency and dates formatted for
  the shop's locale

**Administration (JWT, Admin role)**

- Create, edit, archive, reactivate and duplicate promotions
- Archive library: reactivating reuses the image, with no new upload
- Category CRUD
- Shop settings: identity, branding, location, contact, commercial, checkout and
  opening hours
- Insights: conversion funnel, per-promotion performance, sales summary,
  operational alerts
- CSV export for analysis outside the system
- Audit trail of every administrative action

**What it deliberately does not do**

Online payment; customer accounts; stock control; point of sale; tax invoices.

---

## Privacy by construction

The point that shaped the design the most:

| Data | Where it lives |
|---|---|
| Name, phone, CPF (Brazilian tax ID), postcode, address | **Only in the visitor's browser** (`localStorage`) and in the WhatsApp message |
| Items, quantities, amounts, delivery type, city | Database (`orders`, `order_items`) |
| Usage events | Database (`analytics_events`), keyed by a random `sessionStorage` session id — no IP, no user agent, no cookie |

This is not a promise in prose: `CreateOrderDto` has no field for personal data,
the tables have no column for it, and `NoPersonalDataTests` fails the build if
anyone adds one — the assertion runs against the mapped EF model, not against the
source text. Raw events are rolled up into `analytics_daily` and deleted after
the retention period.

The `/privacy` page explains this to the shop's visitors.

---

## Architecture

```
                     Browser
                        │
                        ▼
              nginx  (frontend)
        /  ·  /api/  ·  /images/  ·  /promotionsHub
                        │
                        ▼
              ASP.NET Core 9  (backend)
              Controllers → Services → EF Core
                    │              │
                    ▼              ▼
              MySQL 8          Redis 7
            (migrations)   (versioned cache)
```

nginx serves the SPA and is the only public host: the frontend calls `/api/v1`
relatively, so no backend URL is baked into the bundle. Migrations are applied by
a separate `migrator` service, which runs to completion before the backend
starts — DDL is not coupled to the API's boot.

Decisions and their reasons are in [`docs/adr/`](docs/adr/) (in Portuguese).

---

## Stack

| Layer | Technology |
|---|---|
| Frontend | Vue 3, TypeScript, Vite 7, Pinia, vue-router, vue-i18n, Bootstrap 5 |
| Backend | ASP.NET Core 9, EF Core 9 (Pomelo MySQL), SignalR, Serilog, OpenTelemetry |
| Data | MySQL 8, Redis 7 |
| Auth | JWT + rotating refresh token in an HttpOnly cookie, PBKDF2-HMAC-SHA256 (600,000 iterations) |
| Tests | xUnit + Testcontainers (real MySQL and Redis), Vitest, Playwright |
| Infra | Docker Compose, nginx, GitHub Actions, GHCR, Trivy |

---

## Running locally

Requires Docker and Docker Compose.

**1. Clone and copy the example configuration:**

```bash
git clone https://github.com/EduardoHAnacleto/Pharmacy-System-Demo.git
cd Pharmacy-System-Demo
cp .env.example .env      # Windows: copy .env.example .env
```

**2. Fill in `.env`.** `.env.example` ships with the passwords **blank** on
purpose — no committed placeholder that could reach a server by accident.
Copying it without filling it in does not start the stack. The seven required
values:

```
MYSQL_ROOT_PASSWORD=     MYSQL_USER=     MYSQL_PASSWORD=
REDIS_PASSWORD=          JWT_SIGNING_KEY=
ADMIN_SEED_USERNAME=     ADMIN_SEED_PASSWORD=
```

`JWT_SIGNING_KEY` needs 32+ characters — the API refuses to start with fewer.
Generate the passwords with `openssl rand -base64 48`. Don't use `$`, `#` or
quotes in the values: compose expands `$` and treats `#` as a comment.

**3. Check and start:**

```bash
docker compose config >/dev/null && echo ok    # validates without starting anything
docker compose up --build -d
```

If a required value is missing, compose stops at once and names the variable,
instead of letting MySQL fail later with `container storefront_db is unhealthy`.

`STORE_WHATSAPP_NUMBER` is optional: when set, the environment owns the WhatsApp
number; when empty, the `/admin/settings` screen does. The other optional
settings are in [`docs/OPERACOES.md`](docs/OPERACOES.md) §1 (in Portuguese).

- Storefront: <http://localhost>
- Administration: <http://localhost/login>
- Health: <http://localhost:5000/health> and `/health/ready`

### I just want to see it running

To look at the project without configuring anything, there is a throwaway stack
that generates its own credentials:

```powershell
.\scripts\test-up.ps1      # Windows
```

```bash
./scripts/test-up.sh       # Linux/macOS
```

The script creates a `.env.test` with random passwords, validates the
configuration and starts everything. At the end it prints the URLs and the admin
username and password.

| | |
|---|---|
| Storefront | <http://localhost:8080> |
| Administration | <http://localhost:8080/login> |
| Swagger | <http://localhost:5001/swagger> |

It uses its own project name, containers, ports and volumes, so it lives
alongside a real installation on the same machine without touching its
database. To tear it down and delete its data:

```bash
docker compose --env-file .env.test \
  -f docker-compose.yml -f docker-compose.test.yml down -v
```

> It is a test stack: it runs in `Development`, with Swagger and exception pages
> on, and publishes its ports on `127.0.0.1` only. Don't use it for anything
> beyond looking at the project on your own machine.

Without Docker, for development:

```bash
# Backend — needs a reachable MySQL and Redis
cd backend
dotnet ef database update
dotnet run

# Frontend, in another terminal
cd frontend
npm ci
npm run dev            # http://localhost:5173, proxied to the backend
```

Deployment details, variables, start-up order, backups and credential rotation
are in [`docs/OPERACOES.md`](docs/OPERACOES.md) (in Portuguese).

---

## Tests

```bash
# Backend — Testcontainers starts a real MySQL and Redis
cd backend && dotnet test

# Frontend
cd frontend
npm run type-check
npm run lint
npm run test:unit
npm run test:e2e
```

The integration tests **skip** (rather than falsely pass) when no Docker is
available. The real check is CI, which has a daemon.

---

## Structure

```
Pharmacy-System-Demo
├── backend/                 ASP.NET Core 9 — the Storefront.Api project
│   ├── Controllers/         HTTP
│   ├── Services/            business rules
│   ├── Data/                AppDbContext
│   ├── Migrations/          owner of the schema
│   ├── DTOs/  Models/  Mapping/  Hubs/  Options/  Infrastructure/
│   └── Dockerfile           build, migrations-build, migrator, api
├── frontend/                Vue 3 + Vite
│   └── src/                 views, components, stores, services, i18n, utils
├── tests/                   Storefront.Api.Tests (outside backend/: the web SDK globs **/*.cs)
├── database/upgrades/       baseline for databases created before the migrations
├── docs/                    plan, runbook, ADRs, data model (in Portuguese)
├── scripts/backup.sh
└── docker-compose.yml       db, redis, migrator, backend, frontend
```

---

## CI/CD

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) on every push and PR:

- **Backend** — Release build with `TreatWarningsAsErrors`, `dotnet format --verify-no-changes`,
  `dotnet ef migrations has-pending-model-changes` (fails if the model drifts from
  the migrations) and `dotnet test`
- **Frontend** — `type-check`, `eslint`, `prettier --check`, `vitest`, `build`
- **E2E** — Playwright on Chromium
- **Compose** — validates both stacks against `.env.example`

[`docker.yml`](.github/workflows/docker.yml) publishes `storefront-backend`,
`storefront-migrator` and `storefront-frontend` to GHCR and runs Trivy.

---

## Status and roadmap

The full plan, with the bugs found and what comes next, is in
[`docs/PLANO_DE_MELHORIAS.md`](docs/PLANO_DE_MELHORIAS.md) (in Portuguese).

Known limitations, stated explicitly:

- **The link preview (Open Graph) is static.** WhatsApp's crawler does not run
  JavaScript, so a title loaded from `store_settings` after mount is never read.
  A preview per promotion needs the page rendered on the server.
- **One stack per shop.** Real multi-tenancy (`tenant_id` + resolution by
  subdomain) only pays off with enough customers; see
  [ADR 0005](docs/adr/0005-white-label-antes-de-multi-tenant.md).
- **`name: pharmacy-system` in the compose file keeps the old name.** It
  prefixes the volumes, so changing it without migrating the data starts the
  stack empty. Procedure in [`docs/OPERACOES.md`](docs/OPERACOES.md) §9; the gain
  is only cosmetic.
- **`ItemPromotion` is product and promotion at once.** Splitting it into
  `Product` + `Offer` is a data migration, planned and not yet done.
- **Search uses `LIKE '%term%'`**, which cannot use an index. Fine at this size;
  revisit at tens of thousands of rows.

---

## About

Built by **Eduardo Hipolito Anacleto** — Full-Stack Software Developer,
Auckland, New Zealand.

- 📧 eduardohanacleto@gmail.com
- 💼 <https://linkedin.com/in/eduardohipolitoanacleto>
- 🐙 <https://github.com/EduardoHAnacleto>

License: [MIT](LICENSE).
