# syntax=docker/dockerfile:1
# Hướng dẫn sử dụng cho trang Hỗ trợ (quyết định 79): docker compose truyền thư mục docs làm build context tên "docs"
# (additional_contexts), thay cho stage rỗng này. Build riêng thư mục frontend thì bản build không kèm hướng dẫn.
FROM scratch AS docs

FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
COPY --from=docs . /docs
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
