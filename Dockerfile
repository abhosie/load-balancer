# syntax=docker/dockerfile:1

# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ./src ./src
COPY ./tests ./tests
COPY ./LoadBalancer.sln ./
RUN dotnet restore
RUN dotnet publish src/LoadBalancer.App/LoadBalancer.App.csproj -c Release -o /out

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /out ./
# Default to printing usage; pass config file at runtime
ENTRYPOINT ["/app/LoadBalancer.App"]
CMD ["/app/config.json"]
