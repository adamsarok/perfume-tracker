FROM node:24-alpine AS deps
RUN apk add --no-cache libc6-compat
WORKDIR /app
COPY package.json package-lock.json* ./
RUN npm ci --legacy-peer-deps

FROM node:24-alpine AS builder
WORKDIR /app
COPY --from=deps /app/node_modules ./node_modules
COPY . .
ARG VITE_PERFUMETRACKER_API_ADDRESS=/api
ENV VITE_PERFUMETRACKER_API_ADDRESS=$VITE_PERFUMETRACKER_API_ADDRESS
RUN npm run build

FROM nginx/nginx-unprivileged:alpine AS runner
COPY --from=builder /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --chmod=755 40-listener.sh /docker-entrypoint.d/
EXPOSE 3000 8443
CMD ["nginx", "-g", "daemon off;"]
