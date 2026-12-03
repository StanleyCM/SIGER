FROM node:24-bookworm-slim AS build
WORKDIR /web

COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

COPY index.html vite.config.js ./
COPY src/ ./src/
COPY public/ ./public/
RUN VITE_API_BASE_URL=/ npm run build -- --mode container

FROM nginxinc/nginx-unprivileged:1.30-alpine AS runtime
ENV SIGER_HTTPS_PORT=8443 NGINX_ENVSUBST_FILTER="^SIGER_HTTPS_PORT$"
COPY nginx.conf /etc/nginx/templates/default.conf.template
COPY --from=build /web/dist/ /usr/share/nginx/html/
EXPOSE 8443
