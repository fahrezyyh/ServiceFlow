FROM node:24-alpine AS build
WORKDIR /source
COPY frontend/serviceflow-web/package*.json ./
RUN npm ci --no-fund
COPY frontend/serviceflow-web/ ./
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.28-alpine
COPY frontend/serviceflow-web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /source/dist/serviceflow-web/browser /usr/share/nginx/html
EXPOSE 8080
