# Storefront — a promotions storefront with ordering over WhatsApp

<div align="center">

![.NET](https://img.shields.io/badge/.NET-9-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Vue.js](https://img.shields.io/badge/Vue.js-3-42B883?style=for-the-badge&logo=vue.js&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=for-the-badge&logo=typescript&logoColor=white)
![MySQL](https://img.shields.io/badge/MySQL-8-4479A1?style=for-the-badge&logo=mysql&logoColor=white)
![Cloudflare](https://img.shields.io/badge/Cloudflare-Pages%20%C2%B7%20R2-F38020?style=for-the-badge&logo=cloudflare&logoColor=white)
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

> **Try it live:** [eduardohaporthub.com/projects/pharmacy](https://eduardohaporthub.com/projects/pharmacy),
> inside the portfolio hub, or on its own at
> [pharmacy.eduardohaporthub.com](https://pharmacy.eduardohaporthub.com). The
> sign-in page shows the demo admin account. No setup needed.
>
> **Portfolio demo:** this repository also runs as a self-contained public demo —
> EF Core InMemory instead of MySQL, a seeded fictional shop, periodic resets.
> Hosted, the storefront is static files on Cloudflare Workers and the API runs
> on AWS Lightsail behind Cloudflare Tunnel. To run it locally:
> `docker compose -f docker-compose.demo.yml up -d --build`, then open
> http://localhost:8190. See [README_DEMO.md](README_DEMO.md).

---

## What it does

**Storefront (public, no sign-in)**

- A hero banner with the shop's branding: image, title, tagline and what the shop
  offers (pickup, delivery, minimum order); from 768 px up, the shop's name gets a
  line of its own. The image is set in `/admin/settings`: "Upload a picture" (JPEG,
  PNG or WebP, up to 5 MB, stored alongside the promotion images) or, in the
  "Hero image URL" field, a path on the site, such as `/topo.jpg` in
  `frontend/public/`, or an https address. If it is left blank, or fails to load,
  a neutral placeholder is shown
- Promotions grid with infinite scroll, served from Cloudflare's cache: a change
  made in the admin shows up for anyone opening the shop within ~1 minute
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

The `/about` page ("About & Privacy", in the footer) explains this to the shop's
visitors, along with who the shop is and how to buy; the old `/privacy` address
leads to the same page.

---

## Architecture

**Production** — as cheap as possible, with Cloudflare's edge absorbing the
traffic ([ADR 0009](docs/adr/0009-cloudflare-na-frente-ec2-so-com-api-e-banco.md) (in Portuguese)),
and the API on a Lightsail VPS with continuous deployment ([ADR 0010](docs/adr/0010-lightsail-e-deploy-continuo.md) (in Portuguese)).
Step-by-step guide in [`deploy/README.md`](deploy/README.md) (in Portuguese):

```
                              Browser
              ┌──────────────────┼──────────────────────┐
              ▼                  ▼                      ▼
     loja.<domain>       api.<domain>            img.<domain>
   Cloudflare Pages    Cloudflare cache           Cloudflare R2
   (SPA, static)       (public reads,           (images, immutable)
                         ~1 min) │
                                 ▼  Cloudflare Tunnel (no open ports)
                     ┌──── Lightsail (2 GB, x86) ────┐
                     │  ASP.NET Core 9 → MySQL 8.4   │
                     │  in-memory cache (ADR 0006)   │
                     └───────────────────────────────┘
```

The SPA calls the API at the origin set at build time (`VITE_API_BASE_URL`).
Public reads go out with `Cache-Control: public, s-maxage` and are served by the
edge; the VPS only receives what changes data, the admin, and one request per URL
per minute from each Cloudflare point of presence. Images never pass through the
VPS.

**All in one** — the same API, for local testing and for anyone who prefers a
single server: nginx serves the SPA and proxies `/api/` and `/images/` on the same
origin, and images are kept on disk (`docker-compose.yml`). In either topology,
migrations are applied by a separate `migrator` service, which runs to completion
before the API starts — DDL is not coupled to the boot.

Decisions and their reasons are in [`docs/adr/`](docs/adr/) (in Portuguese).

---

## Stack

| Layer | Technology |
|---|---|
| Frontend | Vue 3, TypeScript, Vite 7, Pinia, vue-router, vue-i18n, Bootstrap 5 |
| Backend | ASP.NET Core 9, EF Core 9 (Pomelo MySQL), AWS SDK S3 (for R2), Serilog, OpenTelemetry |
| Data | MySQL 8.4 LTS; in-memory read cache; images in Cloudflare R2 or on disk |
| Auth | JWT + rotating refresh token in an HttpOnly cookie, PBKDF2-HMAC-SHA256 (600,000 iterations) |
| Tests | xUnit + Testcontainers (real MySQL and MinIO), Vitest, Playwright |
| Infra | Cloudflare Pages, R2, Tunnel and cache; Lightsail; Docker Compose; GitHub Actions (CI and deployment); nginx in all-in-one mode |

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
Copying it without filling it in does not start the stack. The six required
values:

```
MYSQL_ROOT_PASSWORD=     MYSQL_USER=     MYSQL_PASSWORD=
JWT_SIGNING_KEY=         ADMIN_SEED_USERNAME=     ADMIN_SEED_PASSWORD=
```

`JWT_SIGNING_KEY` needs 32+ characters — the API refuses to start with fewer.
Generate the passwords with `openssl rand -base64 48`. Don't use `$`, `#` or
quotes in the values: compose expands `$` and treats `#` as a comment.

**3. Check and start:**

```powershell
.\scripts\env-doctor.ps1     # Windows
```

```bash
./scripts/env-doctor.sh       # Linux/macOS
docker compose up --build -d
```

`env-doctor` reads `.env`, changes nothing and never prints a password — only
whether it is filled in and how long it is. It checks for what `docker compose config`
on its own does not explain: the file saved as `.env.txt` (Explorer hides the
extension), the file saved as UTF-16 (PowerShell 5.1's `>` writes it that way and
compose reads it as noise), a `$` or a ` #` that compose silently swallows, and a
`JWT_SIGNING_KEY` that is too short — which gets past compose and brings the API
down later. At the end it runs `docker compose config` itself, as a confirmation.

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

If any of those ports is already taken, the script warns you before starting
anything and accepts others — on Windows, IIS often holds 8080, and Hyper-V and
WSL2 reserve ranges that `netstat` shows as free:

```powershell
.\scripts\test-up.ps1 -StorefrontPort 8081 -ApiPort 5002
```

```bash
STOREFRONT_PORT=8081 API_PORT=5002 ./scripts/test-up.sh
```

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

### Simulating production (Cloudflare + Lightsail) on your machine

```powershell
.\scripts\cloud-local-up.ps1
```

It starts the API and MySQL as on the VPS (same memory settings), a MinIO
standing in for R2, and serves the storefront with the official Cloudflare Pages
emulator (`wrangler pages dev`) — on **different origins**, as in production. This
is what exercises CORS, the cross-origin sign-in cookie, the analytics beacon and
images coming from another host. Storefront at <http://127.0.0.1:8788>;
credentials in `deploy/local-cloud/.env.cloudsim`. Details in
[`deploy/README.md`](deploy/README.md).

Without Docker, for development:

```bash
# Backend — needs a reachable MySQL
cd backend
dotnet ef database update
dotnet run

# Frontend, in another terminal
cd frontend
npm ci
npm run dev            # http://localhost:5173, proxied to the backend
```

Deployment details, variables, start-up order, backups and credential rotation
are in [`docs/OPERACOES.md`](docs/OPERACOES.md).

---

## Tests

```bash
# Backend — Testcontainers starts a real MySQL and MinIO (S3, standing in for R2)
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
│   ├── DTOs/  Models/  Mapping/  Options/  Infrastructure/
│   └── Dockerfile           build, migrations-build, migrator, api
├── frontend/                Vue 3 + Vite
│   └── src/                 views, components, stores, services, i18n, utils
├── tests/                   Storefront.Api.Tests (outside backend/: the web SDK globs **/*.cs)
├── database/upgrades/       baseline for databases created before the migrations
├── deploy/
│   ├── lightsail/           production: compose (API + MySQL + cloudflared), deploy, backup, VPS bootstrap
│   ├── local-cloud/         the same split, simulated on your machine
│   └── README.md            step by step: Cloudflare + Lightsail + GitHub
├── docs/                    plan, runbook, ADRs, data model (in Portuguese)
├── scripts/                 test-up, cloud-local-up, env-doctor, backup
└── docker-compose.yml       all in one: db, migrator, backend, frontend (nginx)
```

---

## CI/CD

[`ci.yml`](.github/workflows/ci.yml) on every pull request, and before every deployment:

- **Backend** — Release build with `TreatWarningsAsErrors`, `dotnet format --verify-no-changes`,
  `dotnet ef migrations has-pending-model-changes` (fails if the model drifts from
  the migrations) and `dotnet test`
- **Frontend** — `type-check`, `eslint`, `prettier --check`, `vitest`, `build`
- **E2E** — Playwright on Chromium
- **Compose** — validates every stack, the production one included, against the `.env.example` files
- **Deploy scripts** — ShellCheck, and the executable bit on the scripts that run on the VPS

In the original project, on every push to `main`, `release.yml` runs CI,
publishes `storefront-backend` and `storefront-migrator` to GHCR (`sha-<commit>`),
runs Trivy and calls `deploy.yml`: the API goes to the VPS over SSH, with a
database dump beforehand and an automatic rollback if it fails to start, and then
the storefront goes to Pages. To go back to a version, run **Deploy** by hand with
that version's commit. Configuration in [`deploy/README.md`](deploy/README.md).

This demo repository has neither workflow: it never deploys the real shop.
[`demo.yml`](.github/workflows/demo.yml) takes their place, running the same
`ci.yml` and then publishing the demo's own API image (see
[README_DEMO.md](README_DEMO.md)).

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
  [ADR 0005](docs/adr/0005-white-label-antes-de-multi-tenant.md) (in Portuguese).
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

Licence: all rights reserved; the source is available for evaluation only (terms in [LICENSE](LICENSE)). Production or commercial use requires a written agreement.
