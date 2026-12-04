# Sandbox image for .NET workspaces (plan.md, section 6). Built with: docker compose --profile sandbox build
# Bench tasks run offline: the NuGet packages they need are restored into /opt/nuget/packages at build time.

# Stage 1: restore and run the smoke project to fill the package cache.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS packages
ENV NUGET_PACKAGES=/opt/nuget/packages \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /smoke
COPY smoke/ ./
RUN dotnet test

# Stage 2: the sandbox itself.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404
RUN apt-get update \
    && apt-get install --yes --no-install-recommends ripgrep \
    && rm -rf /var/lib/apt/lists/* \
    && userdel --remove ubuntu \
    && useradd --uid 1000 --create-home --shell /bin/bash agent \
    && git config --system --add safe.directory /workspace \
    && git config --system core.autocrlf input \
    && git config --system core.safecrlf false
COPY --from=packages /opt/nuget/packages /opt/nuget/packages
ENV NUGET_PACKAGES=/opt/nuget/packages \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    DOTNET_GENERATE_ASPNET_CERTIFICATE=false
USER agent
WORKDIR /workspace
