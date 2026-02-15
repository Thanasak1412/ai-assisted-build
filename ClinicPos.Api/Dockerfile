FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ClinicPos.Api/ClinicPos.Api.csproj ClinicPos.Api/
RUN dotnet restore ClinicPos.Api/ClinicPos.Api.csproj

COPY ClinicPos.Api/. ClinicPos.Api/
WORKDIR /src/ClinicPos.Api
RUN dotnet publish -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "ClinicPos.Api.dll"]
