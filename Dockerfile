# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Rasid.Domain/Rasid.Domain.csproj src/Rasid.Domain/
COPY src/Rasid.Application/Rasid.Application.csproj src/Rasid.Application/
COPY src/Rasid.Infrastructure/Rasid.Infrastructure.csproj src/Rasid.Infrastructure/
COPY src/Rasid.Web/Rasid.Web.csproj src/Rasid.Web/
RUN dotnet restore src/Rasid.Web/Rasid.Web.csproj
COPY src/ src/
RUN dotnet publish src/Rasid.Web/Rasid.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
# The keys volume is created from this folder, so it starts owned by the app user.
RUN mkdir /keys && chown app /keys
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Rasid.Web.dll"]
