# =====================
# BUILD
# =====================
# Built on the host's native platform: the output is static files, identical for
# every target architecture, so there is nothing to gain from emulating arm64.
FROM --platform=$BUILDPLATFORM node:20-alpine AS build
WORKDIR /app

COPY package*.json ./
RUN npm ci

COPY . .

# No build-time configuration. Everything shop-specific — including the WhatsApp
# number — is fetched from /api/v1/store-settings at runtime, so one image serves
# every shop and changing a number needs no rebuild.
#
# The exception is the Portfolio demo build (target `demo`, see README_DEMO.md),
# which passes these. Empty, as in every other build, they change nothing.
ARG VITE_DEMO_MODE=""
ARG VITE_API_BASE_URL=""
ARG VITE_DEMO_USERNAME=""
ARG VITE_DEMO_PASSWORD=""
ENV VITE_DEMO_MODE=$VITE_DEMO_MODE \
    VITE_API_BASE_URL=$VITE_API_BASE_URL \
    VITE_DEMO_USERNAME=$VITE_DEMO_USERNAME \
    VITE_DEMO_PASSWORD=$VITE_DEMO_PASSWORD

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
