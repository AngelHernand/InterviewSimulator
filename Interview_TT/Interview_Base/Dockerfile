# =====================================================
#  Dockerfile para Interview_Base (interview-api)
#
#  CONTEXTO DE BUILD: raíz del monorepo (InterviewSimulator/)
#  Usado por:
#    - docker-compose.yml (raíz)           context: .
#    - Interview_TT/docker-compose.yml     context: ..
#
#  Razón: Interview_Base referencia src/SharedContracts
#  (class library fuera de Interview_TT/).
# =====================================================

# ── Build stage ──────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore (cachear capa NuGet) — restore por csproj jala transitivamente
# las ProjectReference (SharedContracts), así no necesitamos la .sln vieja.
COPY Interview_TT/Interview_Base/Interview_Base.csproj             Interview_TT/Interview_Base/
COPY Interview_TT/Interview_Base.Tests/Interview_Base.Tests.csproj Interview_TT/Interview_Base.Tests/
COPY src/SharedContracts/SharedContracts.csproj                    src/SharedContracts/
COPY Voz_module/src/InterviewSimulator.Voz.Core/InterviewSimulator.Voz.Core.csproj Voz_module/src/InterviewSimulator.Voz.Core/
RUN dotnet restore Interview_TT/Interview_Base/Interview_Base.csproj && \
    dotnet restore Interview_TT/Interview_Base.Tests/Interview_Base.Tests.csproj

# Copiar el resto del código
COPY Interview_TT/Interview_Base/        Interview_TT/Interview_Base/
COPY Interview_TT/Interview_Base.Tests/  Interview_TT/Interview_Base.Tests/
COPY src/SharedContracts/                src/SharedContracts/
# Interview_Base sortea la persona del entrevistador, y para eso necesita el
# catálogo de voces del módulo MS4. Voz.Core es una biblioteca sin dependencias
# pesadas, a propósito, para poder compartirla.
COPY Voz_module/src/InterviewSimulator.Voz.Core/ Voz_module/src/InterviewSimulator.Voz.Core/

# Build
WORKDIR /src/Interview_TT/Interview_Base
RUN dotnet build -c Release -o /app/build

# ── Test stage (se ejecuta con --target test) ────────
FROM build AS test
WORKDIR /src/Interview_TT/Interview_Base.Tests
RUN dotnet test -c Release --no-restore --verbosity normal

# ── Publish stage ────────────────────────────────────
FROM build AS publish
WORKDIR /src/Interview_TT/Interview_Base
RUN dotnet publish -c Release -o /app/publish /p:UseAppHost=false

# ── Runtime stage ────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
EXPOSE 8080

# curl para healthcheck (docker healthcheck + /health endpoint)
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
  CMD curl -fs http://localhost:8080/health || exit 1

COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Interview_Base.dll"]
