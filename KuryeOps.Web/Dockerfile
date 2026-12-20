# transvia-web (KuryeOps.Web): çok aşamalı imaj. Bağlam depo kökü:
#   docker build -f KuryeOps.Web/Dockerfile --build-arg APP_VERSION=$(git rev-parse --short HEAD) -t transvia-web .
# Sır yok: bağlantı dizesi, parolalar ve anahtarlar çalışma anında ortam değişkeniyle gelir.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY KuryeOps.Web/KuryeOps.Web.csproj KuryeOps.Web/
RUN dotnet restore KuryeOps.Web/KuryeOps.Web.csproj
COPY KuryeOps.Web/ KuryeOps.Web/
RUN dotnet publish KuryeOps.Web/KuryeOps.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ARG APP_VERSION=dev
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    ASPNETCORE_ENVIRONMENT=Production \
    APP_VERSION=${APP_VERSION}
EXPOSE 8080
COPY --from=build /app/publish .
# Tohum dosyaları (seed-demo, seed-yemek komutları /app/../docs/seed altına bakar).
COPY docs/seed/demo-seed.json docs/seed/yemek-seed.json /docs/seed/
# Kurye belgeleri ve veri koruma anahtarları için yazılabilir klasörler.
RUN mkdir -p /app/App_Data/kurye-belgeleri /home/app/.aspnet/DataProtection-Keys \
    && chown -R $APP_UID /app/App_Data /home/app/.aspnet
USER $APP_UID
ENTRYPOINT ["dotnet", "KuryeOps.Web.dll"]
