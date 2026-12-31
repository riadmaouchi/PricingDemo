FROM node:26.15.0-alpine@sha256:86e5f875d14818ce8131f24a3e8936c20694140045b8f03b645e60534852424e AS build
WORKDIR /web
COPY package.json package-lock.json .npmrc ./
COPY packages/desk-kit/package.json packages/desk-kit/
COPY apps/client/package.json apps/client/
COPY apps/cockpit/package.json apps/cockpit/
COPY apps/exploration/package.json apps/exploration/
RUN npm ci --ignore-scripts
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.31.7-alpine-slim@sha256:a8cb0f33d51fa107c96fd2bd3a71aaf564ec131e9d2bdf8700944f0ed8b170d7 AS desk-server
USER root
RUN apk upgrade --no-cache
USER 101
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 8080

FROM desk-server AS desk-built-on-the-workstation
COPY dist /usr/share/nginx/html

FROM desk-server
COPY --from=build /web/dist /usr/share/nginx/html
