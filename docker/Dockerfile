FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine3.22 AS runtime

LABEL description="MedLink LIS"

RUN apk update && \
    apk upgrade && \
    apk add --update --no-cache \
    tzdata \
    ca-certificates \
    curl \
    icu-libs \
    icu-data-full \
    && apk add --update --no-cache \
    fontconfig \
    msttcorefonts-installer \
    && update-ms-fonts \
    && fc-cache -f \
    && cp /usr/share/zoneinfo/Europe/Kiev /etc/localtime \
    && echo "Europe/Kiev" > /etc/timezone \
    && apk del tzdata \
    && apk add --update --no-cache nginx supervisor

ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

FROM node:22-alpine3.22 AS web-prebuild

WORKDIR /build

COPY src/MedLink.LIS.Web/package.json src/MedLink.LIS.Web/package-lock.json ./

RUN npm ci

FROM web-prebuild AS web

ARG LAB_ORIGIN
ARG OIDC_AUTHORITY

COPY src/MedLink.LIS.Web/ ./

RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine3.22 AS build

WORKDIR /build

COPY . .

COPY --from=web /build/dist/spa/ ./src/MedLink.LIS.Api/wwwroot/

WORKDIR "/build/src/MedLink.LIS.Api"

RUN dotnet restore && dotnet build -c Release && dotnet publish -c Release -o output

FROM runtime

WORKDIR /lis.api

COPY --from=build /build/src/MedLink.LIS.Api/output .

COPY docker/supervisor.conf /etc/supervisord.conf
COPY docker/nginx.conf /etc/nginx/nginx.conf
COPY docker/default.conf /etc/nginx/http.d/default.conf

ENV Kestrel__Endpoints__Http__Url=http://0.0.0.0:5051

EXPOSE 80 5051

STOPSIGNAL SIGQUIT

CMD ["/usr/bin/supervisord", "-n", "-c", "/etc/supervisord.conf"]
