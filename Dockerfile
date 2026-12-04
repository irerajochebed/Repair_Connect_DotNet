FROM node:24-bookworm-slim AS frontend
WORKDIR /ui
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore
COPY RepairConnect.csproj ./
RUN dotnet restore RepairConnect.csproj
COPY . .
RUN dotnet publish RepairConnect.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false
RUN dotnet ef migrations bundle --project RepairConnect.csproj --configuration Release --output /app/efbundle --force

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrator
WORKDIR /app
COPY --from=build /app/efbundle ./efbundle
USER app
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=build /app/publish .
COPY --from=frontend /ui/dist/ ./wwwroot/
RUN mkdir -p /app/App_Data/technician-documents && chown -R app:app /app/App_Data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "RepairConnect.dll"]
