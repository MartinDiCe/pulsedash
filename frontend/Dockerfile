# PulseDash front (Angular) served by nginx. Build context: this folder.
FROM node:24.15.0-alpine AS build
WORKDIR /ui
COPY package*.json ./
RUN npm install --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginx:1.27-alpine
# API_URL: where nginx forwards /api, /branding and /swagger (the backend container by default).
ENV API_URL=http://backend:3000
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /ui/dist/reports-dashboard/browser /usr/share/nginx/html
EXPOSE 80
