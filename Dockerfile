# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Mizan.Domain/Mizan.Domain.csproj src/Mizan.Domain/
COPY src/Mizan.Application/Mizan.Application.csproj src/Mizan.Application/
COPY src/Mizan.Infrastructure/Mizan.Infrastructure.csproj src/Mizan.Infrastructure/
COPY src/Mizan.Web/Mizan.Web.csproj src/Mizan.Web/
RUN dotnet restore src/Mizan.Web/Mizan.Web.csproj
COPY src/ src/
RUN dotnet publish src/Mizan.Web/Mizan.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Mizan.Web.dll"]
