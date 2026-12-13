# NUQLA — Smart mobility
Monorepo for Rider (60 screens), Captain (53 screens), Control (75 screens), and ASP.NET Core .NET 10 backend.
- apps/: Flutter applications and design render tests
- backend/: API, Application, Domain, Infrastructure, Contracts and xUnit projects
- packages/: shared Dart packages, generated API client
- docs/architecture/: architecture and state diagrams
- docs/contracts/: OpenAPI v1 and screen traceability
- docs/backlog.json: 32 planned work items corresponding to GitHub issues
- infra/: deployment scaffolding
- tools/: contract generators and verification
Current status: initial foundation and proposed contract; only health API is implemented. Business workflows, persistence, external providers and end-to-end integration are pending. Private original Figma archives and visual evidence remain on the development server.
Run backend: cd backend && dotnet test Nuqla.sln
Run client: cd packages/nuqla_api_client && dart pub get && dart test
Run app: cd apps/rider && flutter pub get && flutter test
