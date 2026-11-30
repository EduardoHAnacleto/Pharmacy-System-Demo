# =====================
# BUILD
# =====================
# Node 22, not 20: vue-i18n 11.4 and its @intlify packages declare node >= 22,
# and lint-staged >= 22.22.1. Node 20 still built the bundle, but with an
# EBADENGINE warning per package and on a runtime those packages no longer test.
# Keep in step with .github/workflows/ci.yml and "engines" in package.json.
FROM node:22-alpine AS build
WORKDIR /app

COPY package*.json ./
RUN npm ci

COPY . .

# Nothing shop-specific at build time. Everything about a shop — including the
# WhatsApp number — is fetched from /api/v1/store-settings at runtime, so one
# image serves every shop and changing a number needs no rebuild.
#
# One fact about the deployment is: which languages it offers. ENABLED_LOCALES
# in .env reaches here as a build arg (docker-compose.yml), so the page is in
# the default language from its first paint - its <html lang>, its title, the
# link preview, the installed app's name - instead of Portuguese until the API
# answers. Empty: every language. A language with no translations fails here.
# Changing it means rebuilding this image; the API enforces the list at runtime
# either way.
ARG VITE_ENABLED_LOCALES=

# The Portfolio demo build (target `demo`, see README_DEMO.md) also passes
# these. Empty, as in every other build, they change nothing.
ARG VITE_DEMO_MODE=""
ARG VITE_API_BASE_URL=""
ARG VITE_DEMO_USERNAME=""
ARG VITE_DEMO_PASSWORD=""
ARG DEMO_FRAME_ANCESTORS=""

RUN npm run build

# =====================
# DEMO RUNTIME
# =====================
# Static SPA only, embeddable by the portfolio hub. FRAME_ANCESTORS is read at
# container start, so the hub's domain needs no rebuild.
FROM nginx:alpine AS demo

ENV FRAME_ANCESTORS="'self' http://localhost:3010"

COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.demo.conf.template /etc/nginx/templates/default.conf.template

EXPOSE 80

# =====================
# RUNTIME
# =====================
# Last, so a build without --target keeps producing the regular image.
FROM nginx:alpine AS runtime

COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 80
