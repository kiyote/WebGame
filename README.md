# WebGame

A browser game foundation with an authoritative C# / ASP.NET Core server and a
TypeScript / PixiJS client. Kestrel serves the client, the public
`GET /api/health` endpoint, and the authenticated SignalR hub on the same origin.
The current gameplay shell exercises chat, system notifications, player
presence, and reconnects.

## Code map

| Location | Responsibility |
| --- | --- |
| [Server](src/server), [Program.cs](src/server/Program.cs) | .NET 11 host, DI, authentication, and HTTP pipeline |
| [Game library](src/game) | Server-referenced gameplay models and logic, starting with ship blueprints backed by Kiyote.Code grids |
| [AppHub.cs](src/server/Hubs/AppHub.cs), [Scene](src/server/Scene/README.md) | SignalR connection lifecycle, client commands, and server-owned scene state |
| [Client](src/client/src), [main.ts](src/client/src/main.ts) | Browser entry point, SignalR client, and PixiJS game UI; static assets are in [public](src/client/public) |
| [Server tests](test/server), [browser tests](test/client/e2e) | NUnit/VSTest integration tests and Playwright Chromium flows |

The [solution](WebGame.slnx) uses shared build settings in
[Directory.Build.props](Directory.Build.props) and centralized NuGet versions in
[Directory.Packages.props](Directory.Packages.props). Follow
[Copilot instructions](.github/copilot-instructions.md) for coding conventions,
including the PixiJS-first rule for authenticated UI. The generated
`src/server/wwwroot` is build output; do not edit or commit it.

## Client/server contract

- The client sends commands through `/hubs/app` and opens one `WatchScene`
  stream per connection. Each item is a complete **server-filtered** snapshot
  of `{ id, kind, data }` objects. Replace the client view by ID: omission means
  removal, reconnect starts with a fresh view, and intermediate updates may
  be skipped.
- Feature managers own state and publish through `ISceneState`. Use stable IDs
  and explicitly preserve the audience on updates; omitting it makes the
  object public. See the [scene guide](src/server/Scene/README.md) for examples.
- `AppHub` supplies caller identity and delegates feature commands to
  `IClient<Feature>Handler` implementations. Examples: the server retains the
  latest 200 chat messages, syncs one roster entry per connection using a
  random public ID, and publishes system notifications through `ISceneNotifications`.
  Roster ping is a client-reported estimate, not server-verified latency.
- Rate limiting is 30 calls per user per hub in a rolling second, shared across
  connections; the initial scene subscription is exempt. An acknowledged call
  can return `{ ok: false, code: "rate_limited", retryAfterMs: 1000 }`.
  `SlowDown` is sent at most once per connection per second and logged at
  Information. Server exception boundaries log handled failures at Error and
  unexpected unhandled exceptions at Critical.

## Run locally

Use the .NET 11 SDK pinned in [global.json](global.json), Node.js 24 LTS (or a
newer supported LTS), and npm. From the repository root:

```sh
npm --prefix src/client ci
npm --prefix src/client run build
dotnet dev-certs https --trust
dotnet run --project src/server --launch-profile https
```

Open <https://localhost:5001>. In Development, set
`Authentication__Development__CredentialsFile` to a private, writable path
outside the repo, then use **Sign up** from `/login`. VS Code's
**WebGame: Build and launch** also builds both projects and starts the debugger.

TypeScript checks types and esbuild bundles the client into the server's static
files. `dotnet build`, `run`, and `publish` do not invoke npm; build the client
first. `npm --prefix src/client run watch` rebuilds JavaScript only; run the
full build after editing HTML/CSS or to check types. Node.js is not needed in
production.

## Test

```sh
dotnet test WebGame.slnx --artifacts-path artifacts/test-server
npm --prefix test/client ci
npm --prefix test/client exec -- playwright install chromium
npm --prefix test/client test
```

Server tests use in-process `WebApplicationFactory` and do not require a client
build. Browser tests build the client and start isolated Kestrel on port 5002
with test-only credentials; leave that port free. Put shared fixtures in
[server TestSupport](test/server/TestSupport) or
[browser e2e/support](test/client/e2e/support).

## Authentication and deployment

`Authentication:Provider` defaults to `Development` in Development and
`Cognito` otherwise. Both use a session cookie; unauthenticated hub requests
return 401. Development alone exposes `/login` and `/signup`. Cognito uses
OIDC with PKCE. Configure `Authentication__Cognito__Authority` (the pool issuer),
`Authentication__Cognito__ClientId`, and `Authentication__Cognito__ClientSecret`.
Register `https://<host>/signin-oidc` as a callback and supply secrets outside
source control.

Build the client before publishing. The deployment is framework-dependent and
needs the matching ASP.NET Core Runtime. When proxying Kestrel, configure HTTPS,
trusted forwarded headers, and WebSocket forwarding.
