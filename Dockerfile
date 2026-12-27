FROM node:22-alpine AS web
WORKDIR /app/web
COPY web/package*.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /app
COPY src/ src/
COPY --from=web /app/src/Condomix.Api/wwwroot src/Condomix.Api/wwwroot
RUN dotnet publish src/Condomix.Api -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Condomix.Api.dll"]
