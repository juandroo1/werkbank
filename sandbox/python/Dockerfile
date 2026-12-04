# Sandbox image for Python workspaces (plan.md, section 6). Built with: docker compose --profile sandbox build
# Bench tasks run offline: pytest is installed at build time into /opt/venv.

# Stage 1: install the test tools into a virtual environment.
FROM python:3.14.10-slim-trixie AS packages
RUN python -m venv /opt/venv \
    && /opt/venv/bin/pip install --no-cache-dir pytest==9.2.0

# Stage 2: the sandbox itself.
FROM python:3.14.10-slim-trixie
RUN apt-get update \
    && apt-get install --yes --no-install-recommends git ripgrep \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --uid 1000 --create-home --shell /bin/bash agent \
    && git config --system --add safe.directory /workspace \
    && git config --system core.autocrlf input \
    && git config --system core.safecrlf false
COPY --from=packages /opt/venv /opt/venv
ENV PATH=/opt/venv/bin:$PATH \
    PYTHONDONTWRITEBYTECODE=1 \
    PIP_DISABLE_PIP_VERSION_CHECK=1
USER agent
WORKDIR /workspace
