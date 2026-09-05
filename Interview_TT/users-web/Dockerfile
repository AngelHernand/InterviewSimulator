# ── Build stage ──────────────────────────────────────
FROM node:20-alpine AS build
WORKDIR /app

COPY package.json package-lock.json* ./
RUN npm ci

COPY . .

# ── Test stage (se ejecuta con --target test) ────────
FROM build AS test
RUN npx vitest run

# ── Production build ─────────────────────────────────
FROM build AS publish
RUN npm run build

# ── Nginx runtime ────────────────────────────────────
FROM nginx:alpine AS final
COPY --from=publish /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 80

# Se usa 127.0.0.1 y NO localhost: nginx escucha solo en IPv4 (0.0.0.0:80), pero
# dentro del contenedor `localhost` resuelve primero a ::1 (IPv6) y el chequeo
# falla con "Connection refused" aunque el servidor esté sano.
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD wget -qO- http://127.0.0.1/ || exit 1
