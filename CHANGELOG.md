# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0] - 2026-05-11

### Added

- **Core Engine**: Akka.NET cluster with Coordinator, Worker, and VirtualUser actors
- **Multi-Protocol Support**: HTTP, gRPC, WebSocket, MQTT, AMQP, Raw TCP/UDP protocol handlers
- **Scenario System**: JSON-based scenario definitions with steps, extractors, assertions, data feeders
- **Load Profiles**: Ramp-up, constant, steps, spike, and custom load profiles
- **Event Sourcing**: Marten/PostgreSQL event store with projections for test lifecycle
- **Metrics Pipeline**: InfluxDB time-series storage with HdrHistogram percentile tracking
- **Real-Time Streaming**: SignalR hub for live metrics (RPS, latency percentiles, error rates)
- **Kafka Integration**: Event streaming for inter-service communication
- **AI Agents**: Semantic Kernel agents for scenario generation, metrics analysis, SLO advisory, test comparison
- **Dashboard**: Blazor Server UI with MudBlazor for test management and real-time monitoring
- **Multi-Tenancy**: Header-based tenant isolation with per-tenant event streams
- **Plugin System**: Hot-loadable protocol plugins via assembly scanning
- **REST API**: Full CRUD for tests, scenarios, metrics, tenants, and AI endpoints
- **Authentication**: JWT Bearer (production) with dev-mode bypass
- **Observability**: OpenTelemetry tracing, Prometheus metrics, Serilog structured logging
- **Deployment**: Docker Compose stack, Helm chart, Kubernetes manifests
- **CI/CD**: GitHub Actions workflows for build, test, and release

[Unreleased]: https://github.com/sbdevman/Thunderbolt/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/sbdevman/Thunderbolt/releases/tag/v0.1.0

