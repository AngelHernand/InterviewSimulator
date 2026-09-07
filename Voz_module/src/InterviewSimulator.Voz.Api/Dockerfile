# =====================================================
#  Dockerfile para InterviewSimulator.Voz.Api (voz-api, MS4)
#
#  CONTEXTO DE BUILD: raíz del monorepo (InterviewSimulator/)
#  Razón: el proyecto referencia src/SharedContracts, que vive
#  fuera de Voz_module/.
#
#  Los MODELOS NO se copian a la imagen: pesan cerca de 600 MB y
#  cambian por su cuenta. Van como bind mount de ./Voz_module/modelos,
#  igual que ./data/qdrant. Ver Voz_module/modelos/README.md.
# =====================================================

# ── Build stage ──────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore primero, para cachear la capa de NuGet.
COPY Voz_module/src/InterviewSimulator.Voz.Core/InterviewSimulator.Voz.Core.csproj       Voz_module/src/InterviewSimulator.Voz.Core/
COPY Voz_module/src/InterviewSimulator.Voz.Engines/InterviewSimulator.Voz.Engines.csproj Voz_module/src/InterviewSimulator.Voz.Engines/
COPY Voz_module/src/InterviewSimulator.Voz.Api/InterviewSimulator.Voz.Api.csproj         Voz_module/src/InterviewSimulator.Voz.Api/
COPY src/SharedContracts/SharedContracts.csproj                                          src/SharedContracts/
RUN dotnet restore Voz_module/src/InterviewSimulator.Voz.Api/InterviewSimulator.Voz.Api.csproj

# Código
COPY Voz_module/src/ Voz_module/src/
COPY src/SharedContracts/ src/SharedContracts/

# ── Publish stage ────────────────────────────────────
FROM build AS publish
WORKDIR /src/Voz_module/src/InterviewSimulator.Voz.Api
RUN dotnet publish -c Release -o /app/publish /p:UseAppHost=false

# ── Runtime stage ────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# whisper.cpp exige AVX/AVX2/FMA/F16C y libgomp para su backend de CPU.
RUN apt-get update && apt-get install -y --no-install-recommends \
        libgomp1 curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=publish /app/publish .

EXPOSE 8080
ENTRYPOINT ["dotnet", "InterviewSimulator.Voz.Api.dll"]
