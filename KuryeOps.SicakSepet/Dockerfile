# transvia-sicak-sepet (KuryeOps.SicakSepet): çok aşamalı imaj. Bağlam depo kökü:
#   docker build -f KuryeOps.SicakSepet/Dockerfile --build-arg APP_VERSION=$(git rev-parse --short HEAD) -t transvia-sicak-sepet .
# Sır yok: Transvia adresi ve API anahtarı çalışma anında ortam değişkeniyle gelir.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY KuryeOps.SicakSepet/KuryeOps.SicakSepet.csproj KuryeOps.SicakSepet/
RUN dotnet restore KuryeOps.SicakSepet/KuryeOps.SicakSepet.csproj
COPY KuryeOps.SicakSepet/ KuryeOps.SicakSepet/
RUN dotnet publish KuryeOps.SicakSepet/KuryeOps.SicakSepet.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ARG APP_VERSION=dev
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    ASPNETCORE_ENVIRONMENT=Production \
    APP_VERSION=${APP_VERSION}
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "KuryeOps.SicakSepet.dll"]
