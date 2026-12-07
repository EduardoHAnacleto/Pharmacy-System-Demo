# Portfolio demo

This repository is the **public demo** of Pharmacy-System: the same storefront and
admin, configured to run as a self-contained sandbox that can be embedded in a
developer portfolio. The original project and its production setup are unchanged;
the demo is an extra hosting environment, `Portfolio`.

It is live at [pharmacy.eduardohaporthub.com](https://pharmacy.eduardohaporthub.com),
and inside the portfolio hub at
[eduardohaporthub.com/projects/pharmacy](https://eduardohaporthub.com/projects/pharmacy).

## What Portfolio mode does

Selected with `ASPNETCORE_ENVIRONMENT=Portfolio`. Every other environment behaves
exactly as before.

| Concern | Production | Portfolio demo |
|---|---|---|
| Database | MySQL, schema by the `migrator` | EF Core InMemory, created with `EnsureCreated` — no MySQL, no migrator |
| Data | Empty shop + first admin from `AdminSeed__*` | A fictional NZ pharmacy: 16 promotions in every state, a month of orders and analytics |
| Reset | Never | Every `Demo__ResetIntervalHours` (default 6) a fresh store is seeded and swapped in atomically — never an empty window |
| Read cache | In the API process (Cloudflare's edge absorbs the public reads) | The same, emptied on every reset |
| Images | Cloudflare R2 (`Storage__Provider=S3`) | On the API's disk, served by the API; `Storage__PublicBaseUrl` is the API's public origin, so their URLs work from the storefront's origin |
| Languages | `ENABLED_LOCALES` | English first (`en-NZ,pt-BR`): the demo opens in English, Portuguese stays one click away |
| Framing | Forbidden (`frame-ancestors 'none'`, `X-Frame-Options: DENY`) | Allowed to the portfolio hub only (`DEMO_FRAME_ANCESTORS`) |
| JWT signing key | Required | Optional — a random one is generated per process if unset |
| Swagger | Development only | On, at `/swagger` |
| WhatsApp number | From the admin screen | Forced to a fictional number; checkout shows the message instead of opening WhatsApp |
| Client IP | Connection address | Taken from a proxy header (`X-Forwarded-For`, or `CF-Connecting-IP` behind Cloudflare Tunnel), so the login rate limit is per visitor |

Product artwork is original, generated for the demo and embedded in the API
assembly (`backend/Demo/Assets`). It is written through the same storage as a
real upload.

## Demo account

| Username | Password | Role |
|---|---|---|
| `demo` | `portfolio-demo` | Admin |

The storefront itself needs no account. The demo's sign-in screen shows these
credentials and can fill them in. They are public on purpose: everything a
visitor changes is undone at the next reset.

## Run it locally

```bash
docker compose -f docker-compose.demo.yml up -d --build
```

| What | URL |
|---|---|
| Storefront | http://localhost:8190 |
| Admin | http://localhost:8190/admin |
| API + Swagger | http://localhost:5190/swagger |

Nothing needs configuring; a signing key in `.env` (see [Signing key](#signing-key))
is optional. The stack uses its own project name (`pharmacy-demo`)
and ports, so it runs alongside the regular and test stacks.

Without Docker, the API alone — nothing else to start, it needs no database
server and no cache server: `dotnet run --project backend --launch-profile portfolio`
(port 5190).

## Configuration

All optional; the defaults are what `docker-compose.demo.yml` uses.

| Variable | Default | Purpose |
|---|---|---|
| `DEMO_CORS_ALLOWED_ORIGINS` | `http://localhost:8190` | Storefront origin(s) allowed to call the API (comma-separated) |
| `DEMO_API_PUBLIC_URL` | `http://localhost:5190` | The API's public origin: baked into the storefront build, and the base of the image URLs the API returns |
| `DEMO_FRAME_ANCESTORS` | `'self' http://localhost:3010` | Who may embed the storefront in an iframe (the portfolio hub) |
| `DEMO_RESET_INTERVAL_HOURS` | `6` | Hours between resets (fractions allowed, e.g. `0.05`); `0` turns them off |
| `DEMO_CLIENT_IP_HEADER` | `X-Forwarded-For` | Header with the real client IP; `CF-Connecting-IP` behind Cloudflare Tunnel |
| `JWT_SIGNING_KEY` | random per process | Signing key, kept in `.env` (git-ignored); keeps sessions across API restarts. See below |
| `DEMO_BACKEND_IMAGE` | `ghcr.io/eduardohanacleto/pharmacy-demo-backend:latest` | API image to pull instead of building |

### Signing key

Without `JWT_SIGNING_KEY` the API invents a key per process, so every restart
signs everyone out. To keep sessions across restarts, put 64 random bytes in the
git-ignored `.env` next to `docker-compose.demo.yml` — never in a committed file:

```bash
echo "JWT_SIGNING_KEY=$(openssl rand -base64 64 | tr -d '\n')" >> .env
```

```powershell
$b = New-Object byte[] 64; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
Add-Content .env "JWT_SIGNING_KEY=$([Convert]::ToBase64String($b))"
```

Then `docker compose -f docker-compose.demo.yml up -d` to recreate the API with
it. Access tokens then survive a restart; refresh tokens do not, because they
live in the InMemory database that a restart reseeds.

The API reads the same settings directly as `Cors__AllowedOrigins`,
`Demo__ResetIntervalHours`, `Demo__AdminUsername`, `Demo__AdminPassword`,
`Proxy__ClientIpHeader`, `Storage__PublicBaseUrl`, `Localization__EnabledLocales`
and `Jwt__SigningKey` (see `backend/appsettings.Portfolio.json`).

## Production layout

The live demo is hosted in two parts:

- **API** — the `backend` service alone on a small x86 VM (a Lightsail
  instance, beside the BarberShop demo's API), reached only through Cloudflare
  Tunnel. Set `DEMO_CLIENT_IP_HEADER=CF-Connecting-IP`,
  `DEMO_API_PUBLIC_URL=https://pharmacy-api.<your-domain>` and
  `DEMO_CORS_ALLOWED_ORIGINS=https://pharmacy.<your-domain>`. The `Demo`
  workflow runs CI and publishes a `linux/amd64` image to
  `ghcr.io/<owner>/pharmacy-demo-backend` on every push to `main`. The server's
  compose file and setup live in PortfolioHub's `deploy/`.
- **Storefront** — a Cloudflare Worker with static assets only, built by
  Workers Builds from this repository on every push to `main`: Worker name
  `pharmacy-demo`, root directory `frontend`, build command `npm run build`,
  deploy command `npx wrangler deploy`, and `NODE_VERSION=22` plus the four
  variables below as build variables. `frontend/wrangler.toml` says what to
  upload (`dist`) and turns on the SPA fallback (an unknown path gets
  `index.html` with a 200). The same build by hand:

  ```bash
  cd frontend
  VITE_DEMO_MODE=true \
  VITE_API_BASE_URL=https://pharmacy-api.<your-domain> \
  VITE_ENABLED_LOCALES=en-NZ,pt-BR \
  DEMO_FRAME_ANCESTORS="'self' https://<your-portfolio-domain>" \
  npm run build
  npx wrangler deploy
  ```

  The real shop's `public/_headers` forbids framing. In the demo build only,
  `vite.config.ts` rewrites that rule in `dist/_headers` to
  `frame-ancestors <DEMO_FRAME_ANCESTORS>` and drops `X-Frame-Options`, keeping
  the other security headers — so the portfolio hub may embed the demo and
  nobody else can. The build fails if that rule is ever not where it expects.

This repository doesn't release or deploy the real shop: upstream's
`release.yml` and `deploy.yml` are removed here, and `demo.yml` runs the same CI
instead.

Keep the storefront and the API on **subdomains of the same domain**
(`pharmacy.` and `pharmacy-api.`). The refresh token is an `HttpOnly`,
`Secure`, `SameSite=Strict` cookie: it travels between sibling subdomains because
they are the same *site*, but would be dropped if the API lived on another domain
— and inside the portfolio's iframe, the hub must share that domain too.
