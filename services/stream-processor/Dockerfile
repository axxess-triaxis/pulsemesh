FROM rust:1.85-bookworm AS build
WORKDIR /src
RUN apt-get update && apt-get install -y --no-install-recommends cmake pkg-config libssl-dev zlib1g-dev && rm -rf /var/lib/apt/lists/*
COPY Cargo.toml Cargo.lock ./
COPY src ./src
RUN cargo build --release --locked

FROM debian:bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates libssl3 && rm -rf /var/lib/apt/lists/* && useradd --system --uid 10001 pulsemesh
COPY --from=build /src/target/release/pulsemesh-stream-processor /usr/local/bin/pulsemesh-stream-processor
USER 10001
ENTRYPOINT ["/usr/local/bin/pulsemesh-stream-processor"]
