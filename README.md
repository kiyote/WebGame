# WebGame

A minimal PixiJS TypeScript client and ASP.NET Core server. The server uses Kestrel to
serve the client, a minimal API, and a SignalR hub on the same origin.

## Structure

- `WebGame.slnx`: C# solution.
- `Directory.Build.props`: shared .NET target framework, nullable, and implicit-using settings.
- `Directory.Packages.props`: centrally managed NuGet package versions.
- `src/client`: WebGame.Client (npm package `webgame.client`).
  - `src`: TypeScript source.
  - `public`: HTML, CSS, and image assets.
- `src/server`: WebGame.Server, targeting .NET 11.
  - `wwwroot`: generated client output; do not edit or commit.
- `test/server`: WebGame.Server.Tests, an NUnit test library in the C# solution.
  - Fixtures mirror the server's folders and namespaces under `WebGame.Server.Tests`.
    Name fixtures after the primary class under test; put shared test setup in `TestSupport`.
- `test/client`: WebGame.Client browser tests (npm package `webgame.client.tests`).
  - `e2e`: Playwright tests written in TypeScript.

Declare or update NuGet versions in `Directory.Packages.props`. Individual C#
projects use versionless `PackageReference` entries.

Projects under the workspace root inherit shared .NET build settings from
`Directory.Build.props` unless they explicitly override them.

C# types use explicit constructors rather than primary constructors.
The build-only `Meziantou.Analyzer` package enforces this with warning `MA0240`,
configured in `.editorconfig` and the shared `BannedSyntaxes.txt` file.
Its other rules are disabled, and the built-in primary-constructor recommendation
is disabled as well.

The client renders a responsive canvas with PixiJS 8 and uses `@pixi/ui` 2 for
UI controls. The starfield behind the game and UI uses a shared texture for
mostly white stars with occasional warm and cool tints. It rotates around the
viewport center when rotation is enabled and drifts along its heading. Components
can set `GameScreen.starfieldLayer.rotationDegreesPerSecond` (default `0`) and
`forwardPixelsPerSecond` (default `24`) independently. Zero stops that motion,
and negative values reverse it. Stars wrap offscreen. Reduced motion pauses both effects.
The starter screen includes a button to
establish a SignalR connection to the server. The upper-right connection status indicator is
red before connecting, green when connected, and shows an unplugged icon
while SignalR attempts to reconnect. PixiJS draws the indicator on the game
canvas, whose accessible description includes the current connection status.
Hover over the indicator to see the average of the last five SignalR round
trips. The client samples immediately after connecting, then every three
seconds after each probe completes, and clears the reading while reconnecting.
After connecting, the centered connection controls disappear and a global chat
panel opens in the lower-left, rendered on the PixiJS canvas. Its input uses an
invisible browser field for keyboard input, paste, and text composition. The
panel displays the latest 100 chat messages as `Sender: Message`. When the
history overflows, drag the scrollbar or use the mouse wheel or touch scrolling.
The latest connection notification appears beneath the entry field.
Select the down arrow above the chat panel to collapse it to notifications only.
Select the up arrow to restore the chat history and message entry.
Press Enter or select **Send** to post; focus stays in the entry
field. Server announcements appear under `Server`. Chat history is local to the
page, and sending is disabled while reconnecting.
Select the gear to the right of the connection indicator to open **Options**.
Under **Chat Text Size**, **Large** enlarges the chat text by 50%, including
messages already in the history. Select **Default** to restore the original
text size. Under **Chat Window Size**, **Wide** makes the chat panel 50% wider
when space allows, without changing the text size. Select **Default** to
restore the original width. Press Escape or select **Close** to dismiss the panel.
The browser saves both choices locally and restores them on reload. They are not
sent to the server. Client components use the shared `ClientOptions` instance
to read or change preferences, for example
`options.setChatTextSize(ChatTextSize.Large)`, without accessing storage directly.

TypeScript checks types without emitting JavaScript, and esbuild bundles the
client and its npm dependencies into a browser ES module. Both are build-only
tools; no Node.js runtime or npm packages need to be deployed with the server.
There is no frontend framework, separate development server, CDN dependency, or
polyfill. The client targets current browsers (`ESNext`) with WebGL or WebGPU;
broad compatibility is intentionally not supported.

Strict checking remains enabled for application code. `skipLibCheck` skips
dependency declaration checks because PixiJS 8.23.0 has a bitmap-font declaration
incompatible with `exactOptionalPropertyTypes`.

### Opt-in SignalR group batching

No existing group uses batching. For a new group, register
`services.AddBatchedGroup("GroupName")`, then inject the keyed `BatchedGroup`
with `[FromKeyedServices("GroupName")]` and call
`EnqueueAsync(type, objectId, tick, payload)`
instead of broadcasting directly. Manage SignalR group membership as usual;
recipients are determined at send time, not enqueue time.
Keep payloads unchanged after enqueueing, as they are serialized when sent.

Each group waits 100 ms between sends by default. The delay adapts between the
configured interval and up to eight times that interval: after three
consecutive high-water samples (at least 75% of
`maxBatchCount` outstanding), it doubles; after five consecutive low-water
samples (at most 25%), it halves. Samples include the in-flight batch and
receiving buffer. The receiving buffer is bounded by `maxBatchCount`; reaching
capacity does not itself flush, and enqueue calls for new keys wait for space
until the next scheduled send. Override the baseline interval and capacity
with `flushInterval` and `maxBatchCount` at registration. The cutoff counts
coalesced items; it is not a byte limit. For each message type and object ID,
only the payload with the greatest tick is retained in the receiving buffer;
an equal tick replaces the prior payload. The payload must be a complete value,
not a delta. Sends are sequential per group. Enqueue completion means
acceptance, not delivery. Batches are in memory and are not retried or drained
on shutdown.

The server sends a `GroupBatch` SignalR event with one argument, for example
`{"items":[{"type":"ScoreChanged","tick":12,"payload":{"objectId":7,"score":42}}]}`. The current client
does not handle this event; add a handler before opting a client-facing group in.

For a typed publishing example, inject `IPositionUpdatePublisher` and call
`EnqueueAsync(group, objectId, tick, heading, position, velocity, cancellationToken)`.
The caller supplies the destination group on each call. The publisher builds a
`PositionUpdate` item with `objectId`, `heading`, and `position` and `velocity`
objects that each expose `x` and `y`. No production caller sends these updates yet.

## Prerequisites

- .NET 11 SDK.
- Node.js 24 LTS (or newer supported LTS) and npm.

## Run locally

From the workspace root:

```sh
npm --prefix src/client ci
npm --prefix src/client run build
dotnet dev-certs https --trust
dotnet run --project src/server --launch-profile https
```

These commands use forward-slash paths and work in PowerShell, Bash, and
other POSIX-compatible shells.

In VS Code, install the C# extension, then press **F5** and choose
**WebGame: Build and launch**. It builds the client and server, starts the
debugger, and opens the app in your browser when the server is ready.

Development responses for HTML, JavaScript, and CSS use `Cache-Control: no-store`
to prevent cached markup from getting out of sync with rebuilt client code.
If a browser still has assets cached from an earlier build, hard-refresh once
with **Ctrl+Shift+R** after restarting the server. Production caching is unchanged.
Client startup failures are logged to the browser console.

Open <https://localhost:5001>. Unauthenticated visits to `/` or `/index.html`
redirect to `/login`. Enter your development credentials and select **Sign in** to return to the
main page, where **Connecting...** is shown while the client connects automatically.
The game UI appears after the SignalR handshake succeeds. If the initial connection
fails or the connection closes, the connection screen offers **Reconnect**.

### Authentication

WebGame uses a protected HttpOnly, SameSite=Lax cookie for subsequent requests
and SignalR connections. Unauthenticated hub requests return HTTP 401 rather
than redirecting to sign-in. Client JavaScript and CSS remain public, as does
`/api/health`. `Authentication:Provider` selects `Development` or `Cognito`.
It defaults to `Development` in the Development environment and `Cognito`
elsewhere. Startup registers the selected provider through
`AddDevelopmentAuthentication` or `AddCognitoAuthentication`. Only the
Development provider exposes `/login` and `/signup`; Cognito returns HTTP 404
for both URLs.

**Development:** `/login` requires HTTPS and uses antiforgery protection and
`no-store`. Set `Authentication__Development__CredentialsFile` to an absolute
path in a private, writable location outside the repository. On
`/login`, choose **Sign up** to create an account. The server creates the parent
directory if needed, writes the credentials file, and stores an Argon2id password hash with a
random salt, never the password itself. Usernames are case-insensitive.
Successful sign-up starts a session immediately and redirects to `/`.
Keep the credentials file out of Git and use it with only one server instance.
The session cookie contains only the account ID and username.
Successful login always redirects to `/`. This provider cannot run outside
Development, and its cookies are not accepted by the Cognito provider.

In Development, authentication tickets use a one-hour sliding lifetime.
An HTTP request after the 30-minute halfway point renews the ticket for another
hour.

**Cognito:** Enable managed login on a Cognito user pool and configure a
confidential app client with the authorization code grant and `openid` scope.
Set the `preferred_username` attribute on user profiles and give the app client
read access to it.
Register `https://<webgame-host>/signin-oidc` as an allowed callback URL. Set:

| Environment variable | Value |
| --- | --- |
| `Authentication__Provider` | `Cognito` (explicit selection, including in Development) |
| `Authentication__Cognito__Authority` | The user pool issuer, e.g. `https://cognito-idp.us-east-1.amazonaws.com/us-east-1_example`, not the managed login domain |
| `Authentication__Cognito__ClientId` | The app client ID |
| `Authentication__Cognito__ClientSecret` | The app client secret, injected from your deployment's secret store |

To test against a real Cognito pool locally, set `Authentication__Provider=Cognito`
and register `https://localhost:5001/signin-oidc` on the app client. Supply the
secret through your local environment rather than a checked-in settings file.
Automated server tests simulate Cognito and use dummy client credentials.

Use HTTPS. If TLS terminates at a reverse proxy, configure trusted forwarded
headers so ASP.NET Core generates the public HTTPS callback URL.
Cognito owns the login form, credentials, and user directory. WebGame uses
OpenID Connect with PKCE. The session cookie keeps the validated `sub` as
`ClaimTypes.NameIdentifier` (`Context.UserIdentifier` in hubs) and a non-blank
`preferred_username` as `ClaimTypes.Name` for display in connection messages.
If `preferred_username` is missing or blank, hubs use the user ID instead.
WebGame stores no user records, passwords, or Cognito tokens. The secure session
cookie expires with the ID token and is not renewed. `/login` is not served in
Cognito mode.

Messages over an existing WebSocket do not renew the cookie, and ticket
expiration does not automatically close an established SignalR connection.

The client retries automatically after an established connection drops. If
the retries are exhausted, use **Reconnect** to try again. A dropped connection
can take about 30 seconds to be detected if the network disappears
without closing the underlying connection (SignalR's default server timeout).

The `AppHub` endpoint is `/hubs/app`. It uses
SignalR's default JSON protocol and transport negotiation, normally WebSockets.
The server-side hub is provided by
the ASP.NET Core shared framework; the client uses `@microsoft/signalr`.
Each authenticated user can invoke up to 30 methods per hub in any rolling
one-second window. Tabs and reconnects share that quota on the same server
instance. Excess invocations are dropped without running the method or closing
the connection. Use `connection.send()` for disposable updates that need no
per-call reply. For acknowledged commands, use `connection.invoke()` and check
for `{ "ok": false, "code": "rate_limited", "retryAfterMs": 1000 }` before
treating the call as successful. The retry delay is a conservative hint, not
a reservation. The server also sends `SlowDown` with the delay in milliseconds
to the calling connection at most once per second.
Every connection automatically joins the `SystemNotification` group, including
after reconnecting. When a client connects, the hub uses the authenticated name
claim if present, or the authenticated user ID otherwise, and logs
"Client abc123 connected as alice." at Information level.
It sends a `ClientConnected` event with one string, such as `"alice connected"`,
to other connections in that group. The connecting client does not receive its
own notification. Clients can register a handler with
`connection.on("ClientConnected", (message) => { /* display notification */ })`.
When a client disconnects, the hub logs its connection ID and authenticated
username at Information level and sends a `ClientDisconnected` event with one
string, such as `"alice disconnected"`, to the remaining connections in the
group. The notification payloads never include the connection ID. SignalR
automatically removes disconnected
connections from groups. Unexpected network loss is reported once SignalR
detects it.
`AppHub` delegates connection lifecycle events to the injected
`ISystemNotificationGroup` service, passing the connection ID and username.
The value is taken from the authenticated connection, never supplied by a
client hub invocation. A connection without a name or user ID fails explicitly.
`SystemNotificationGroup` is a stateless singleton that uses `IHubContext<AppHub>`
to manage group membership and broadcast notifications. It owns an
`ILogger<SystemNotificationGroup>`; its log messages are defined as `ILogger`
extension methods in the partial `SystemNotificationGroupLogMessages` class
using `[LoggerMessage]` source generation.

Authenticated clients can send global chat with
`connection.invoke("SendChatMessage", message)`. The hub rejects blank messages
and messages longer than 500 UTF-16 code units, and the existing hub rate limit
applies. Before broadcasting user chat, `SystemNotificationGroup` passes the
text through its injected `IChatMessageProcessor`. The default implementation
converts standalone ASCII
emoticons such as `:)`, `:-D`, `;)`, `:|`, and `<3` into emoji. Emoticons must be
separated from other text by whitespace, so URLs and other tokens are left
alone. Server announcements are sent as written.
Every connection in `SystemNotification`, including the sender,
receives `ChatMessage` with a single JSON object, for example
`{ "sender": "alice", "message": "Hello everyone!", "severity": "normal" }`. Register with
`connection.on("ChatMessage", ({ sender, message }) => { /* handle chat */ })`.
The sender is the authenticated username. Clients should ignore unknown fields
so the payload can be extended.
Server code can inject `ISystemNotificationGroup` and call
`BroadcastChatMessageAsync(message)` to broadcast without a client invocation.
Those messages use the same event with `null` as the `sender`. Pass
`ChatMessageSeverity.Important` as the second argument to send an `"important"`
announcement, which the chat panel renders in red. Player messages and ordinary
announcements use `"normal"`. Missing or unrecognized severity strings render
normally.

Use this application hub for realtime communication and additional groups for
feature-specific audiences, keeping feature logic in separate services.
When deploying behind
a reverse proxy, enable WebSocket forwarding.

`GET /api/health` remains available for HTTP health checks and returns
`{"status":"ok"}`; it is not used as the UI connection status.

Builds are deliberately explicit: `dotnet build`, `dotnet run`, and
`dotnet publish` do not invoke npm. Build the client first so its output is
available to the server and included in publishing.

To rebuild the browser bundle as you edit, run this in another terminal after the
initial client build:

```sh
npm --prefix src/client run watch
```

Refresh the browser after changes. The esbuild watcher does not type-check;
`npm --prefix src/client run build` performs type-checking before bundling.
Re-run the client build after editing HTML or CSS; the watcher only rebuilds the
JavaScript bundle. For C# hot reload, use
`dotnet watch --project src/server run --launch-profile http` instead of
`dotnet run`.

To build the solution:

```sh
npm --prefix src/client run build
dotnet build WebGame.slnx
```

The generated launch settings also offer an `https` profile. Trust the local
development certificate with `dotnet dev-certs https --trust` before using it.

## Tests

Tests live alongside `src`, not inside the production projects. The server and
browser suites share the test-only credential fixture in `test/server`.
The client test
project has its own npm manifest and lockfile, so browser-testing dependencies
are separate from the application build.

### Server: NUnit

Run from the workspace root:

```sh
dotnet test WebGame.slnx --artifacts-path artifacts/test-server
```

`WebGame.Server.Tests` uses NUnit and the VSTest adapter. Its starter integration
tests exercise the health endpoint and SignalR negotiation through
`WebApplicationFactory`, plus connection logging and broadcasts over in-process
WebSockets. They run in-process without opening a listening port
or requiring a client build. Add future C# unit and integration tests here.

The server uses an explicit internal static `Program` class and `Main` method,
not top-level statements. The test host uses `WebApplicationFactory<AppHub>`
to identify the server assembly. `InternalsVisibleTo` allows the test assembly
to access the internal hub and group types without making them public.
The separate artifacts directory avoids locking the output of a running
development server.

### Client: Playwright

Install dependencies and the matching Chromium browser once:

```sh
npm --prefix src/client ci
npm --prefix test/client ci
npm --prefix test/client exec -- playwright install chromium
```

On Linux, browser system libraries may also be needed. From `test/client`, run
`npx playwright install --with-deps chromium` when preparing that machine.

Run from the workspace root:

```sh
npm --prefix test/client test
```

This type-checks the test code, builds the application client, and starts an
isolated Development Kestrel server at `https://localhost:5002` with test-only
credentials and build output under
`artifacts/test-client`. Playwright stops that server when the run finishes.
It never reuses or stops the development server on port 5001; the test port must
be free. The client build still updates the shared generated `wwwroot` files.

The starter tests exercise login redirects and validation, authenticated initial
connection, failed connection/retry, and
connection loss/reconnection in real Chromium browser contexts. Each test has
its own context, and successful handshakes reach the live test server. Chromium
uses software WebGL so the tests do not require a physical GPU. The suite uses
one worker to avoid software-rendering contention.

Group Playwright specs by user-facing feature or flow, not by implementation
class. Keep cross-feature scenarios with the feature they primarily verify
and put helpers shared by multiple specs in `e2e/support`.
Prefer role/label locators and user-visible outcomes. Pixi buttons live inside
the canvas rather than the DOM, so keep shared canvas coordinates aligned with
layout changes at the fixed test viewport.

For interactive debugging or the last HTML report:

```sh
npm --prefix test/client run test:ui
npm --prefix test/client run test:report
```

Failure screenshots and traces appear in `test/client/test-results`, and the
HTML report appears in `test/client/playwright-report`; both are ignored by Git.
The Playwright VS Code extension can also discover and run these tests. The C#
Dev Kit extension can discover the NUnit tests.

Playwright is the only client test runner for now. Add a unit-test runner such
as Vitest when standalone game logic warrants fast tests without a browser;
avoid mocking PixiJS just to test canvas rendering or SignalR integration.

## Publish for Linux

After restoring npm dependencies, run from the workspace root:

```sh
npm --prefix src/client run build
dotnet publish src/server/WebGame.Server.csproj -c Release -r linux-x64 --self-contained false -o artifacts/linux-x64
```

Choose the runtime identifier at publish time; use `linux-arm64` for ARM64 or
`linux-musl-x64` for an x64 musl-based distribution such as Alpine. No Linux
architecture is hard-coded in the project.

Copy the entire publish directory to the Linux host, which must have the
matching .NET 11 ASP.NET Core Runtime installed. From that directory, run:

```sh
chmod +x WebGame.Server
./WebGame.Server --urls http://0.0.0.0:8080
```

This is a framework-dependent Linux console executable, not a self-contained
deployment or Native AOT binary. Kestrel serves the published client files and
API. Configure production HTTPS at a reverse proxy or explicitly in Kestrel.
