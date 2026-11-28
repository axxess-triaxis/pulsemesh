FROM golang:1.23-alpine AS build
WORKDIR /src
COPY go.mod ./
RUN go mod download
COPY . .
RUN CGO_ENABLED=0 go build -trimpath -ldflags="-s -w" -o /live-gateway .

FROM gcr.io/distroless/static-debian12:nonroot
COPY --from=build /live-gateway /live-gateway
EXPOSE 8082
ENTRYPOINT ["/live-gateway"]
