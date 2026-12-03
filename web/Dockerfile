FROM node:24-alpine AS build
WORKDIR /web
COPY package.json package-lock.json .npmrc ./
RUN npm ci --ignore-scripts
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:alpine-slim AS desk-server
USER root
RUN apk upgrade --no-cache
USER 101
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 8080

FROM desk-server AS desk-built-on-the-workstation
COPY dist /usr/share/nginx/html

FROM desk-server
COPY --from=build /web/dist /usr/share/nginx/html
