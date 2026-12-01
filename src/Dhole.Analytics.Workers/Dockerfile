# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG GITHUB_ACTOR=github-actions
WORKDIR /src
COPY . .
RUN --mount=type=secret,id=github_token,required=true export NuGetPackageSourceCredentials_github="Username=${GITHUB_ACTOR};Password=$(cat /run/secrets/github_token);ValidAuthenticationTypes=Basic" && dotnet restore "src/Dhole.Analytics.Workers/Dhole.Analytics.Workers.csproj" --configfile NuGet.Config
RUN dotnet publish "src/Dhole.Analytics.Workers/Dhole.Analytics.Workers.csproj" -c Release --no-restore -o /app/publish /p:UseAppHost=false
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENV TZ=America/Costa_Rica
USER $APP_UID
ENTRYPOINT ["dotnet","Dhole.Analytics.Workers.dll"]
