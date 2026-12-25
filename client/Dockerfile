FROM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
ARG SOURCE_REVISION=unknown
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build && node scripts/build-info.mjs

FROM nginx:1.30.6-alpine@sha256:0e52bd054126cdc040b1276c0af347aeb02a41b9cfe305d6094767ac30e97949 AS runtime
ARG SOURCE_REVISION=unknown
ENV OPENSHIFT_BUILD_COMMIT=${SOURCE_REVISION}
RUN apk add --no-cache jq \
    && rm /etc/nginx/conf.d/default.conf
COPY --from=build /src/build/ /usr/share/nginx/html/
COPY nginx.conf.tmpl /opt/hets/nginx.conf.tmpl
COPY container-entrypoint.sh /usr/local/bin/hets-client-start
RUN chgrp -R 0 /usr/share/nginx/html /etc/nginx \
    && chmod -R g=u /usr/share/nginx/html /etc/nginx \
    && chmod 755 /usr/local/bin/hets-client-start
USER 1001:0
EXPOSE 8080
ENTRYPOINT ["/usr/local/bin/hets-client-start"]
