# The store site (Angular SSR) for the cloud server (T-71, D86). Built by .github/workflows/deploy.yml from the frontend folder.

FROM node:24-slim AS build
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npx ng build --configuration production

FROM node:24-slim
LABEL org.opencontainers.image.source=https://github.com/tamarmargi/FurnitureStore
WORKDIR /app
ENV NODE_ENV=production
ENV PORT=4000
# The server bundle needs no node_modules: the Angular build puts everything it uses in dist.
COPY --from=build /src/dist/frontend ./dist/frontend
EXPOSE 4000
USER node
CMD ["node", "dist/frontend/server/server.mjs"]
