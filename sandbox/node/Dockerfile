# Sandbox image for TypeScript workspaces (plan.md, section 6). Built with: docker compose --profile sandbox build
# Bench tasks run offline and need no npm packages: tests use `node --test` with built-in type stripping,
# builds use the TypeScript compiler and the Node type definitions installed at build time into /opt/node
# (tsconfig: "typeRoots": ["/opt/node/lib/node_modules/@types"], see smoke/tsconfig.json).

# Stage 1: install the TypeScript compiler and the Node type definitions.
FROM node:26.14.0-trixie-slim AS packages
RUN npm install --global --prefix /opt/node typescript@7.0.2 @types/node@26.6.11 \
    && npm cache clean --force

# Stage 2: the sandbox itself.
FROM node:26.14.0-trixie-slim
RUN apt-get update \
    && apt-get install --yes --no-install-recommends git ripgrep \
    && rm -rf /var/lib/apt/lists/* \
    && userdel --remove node \
    && useradd --uid 1000 --create-home --shell /bin/bash agent \
    && git config --system --add safe.directory /workspace \
    && git config --system core.autocrlf input \
    && git config --system core.safecrlf false
COPY --from=packages /opt/node /opt/node
ENV PATH=/opt/node/bin:$PATH \
    NPM_CONFIG_UPDATE_NOTIFIER=false
USER agent
WORKDIR /workspace
