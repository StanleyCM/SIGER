FROM node:24.23.0-bookworm-slim@sha256:f3690d9da7fcdea20facb2f14f08cbd0f6e442164d8b4bae44f11e850597b48f AS build
WORKDIR /web

COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

COPY index.html vite.config.js ./
COPY src/ ./src/
COPY public/ ./public/
RUN VITE_API_BASE_URL=/ npm run build -- --mode container

FROM ghcr.io/nginx/nginx-unprivileged:1.30.8@sha256:7ade16444ac7cb913655376bf965606e77244aa56e0c1deed4327fc335b0bb10 AS runtime
USER root
# SIGER serves images as static files and does not use the image filter.
RUN apt-get purge --yes --auto-remove nginx-module-image-filter libexpat1
USER 101
ENV SIGER_HTTPS_PORT=8443 NGINX_ENVSUBST_FILTER="^SIGER_HTTPS_PORT$"
COPY nginx.conf /etc/nginx/templates/default.conf.template
COPY --from=build /web/dist/ /usr/share/nginx/html/
EXPOSE 8443
