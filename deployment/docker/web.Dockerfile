# The web application with its security headers. Build from the repository root:
# docker build -f deployment/docker/web.Dockerfile -t protectz-web .
FROM node:24-alpine@sha256:deb5d6677935319519001805859a80efb24b45a7e9e291f574809f3b938eba6f AS build
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json frontend/.npmrc ./
RUN npm ci
COPY frontend/ ./
RUN npx ng build

FROM nginxinc/nginx-unprivileged:1.31-alpine-slim@sha256:a8cb0f33d51fa107c96fd2bd3a71aaf564ec131e9d2bdf8700944f0ed8b170d7
# Security updates since the base image was built.
USER root
RUN apk upgrade --no-cache
USER 101
COPY deployment/docker/web.conf.template /etc/nginx/templates/default.conf.template
COPY deployment/docker/web-headers.conf /etc/nginx/web-headers.conf
COPY --from=build /src/dist/protectz-web/browser /usr/share/nginx/html
# Address of the API as this container sees it.
ENV PROTECTZ_API=http://api:8080 NGINX_ENVSUBST_FILTER=PROTECTZ_
EXPOSE 8080
