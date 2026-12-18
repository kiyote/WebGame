# Scene objects

Inject `ISceneState` on the server. `Set` adds or replaces an object by its
scene-wide ID, including its data and audience. Clients receive only the objects
visible to their connection.

## All clients

```csharp
scene.Set( "door-7", "door", new { Open = false } ); // Add
scene.Set( "door-7", "door", new { Open = true } );  // Update
scene.Remove( "door-7" );                           // Remove for everyone
```

## One client

Use the server's connection ID, not a user ID. Keep the audience on updates;
omitting it makes the object public.

```csharp
var audience = SceneAudience.Only( connectionId );
scene.Set( "hint-7", "notification", new { Message = "Find the key" }, audience );
scene.Set( "hint-7", "notification", new { Message = "Open the door" }, audience );
scene.Remove( "hint-7" ); // Only this client could see it
```

Objects scoped to one connection are also removed when it disconnects. Use
distinct IDs for different clients' private copies.

To hide a shared object from one connection without deleting it, replace its
audience with `EveryoneExcept`:

```csharp
scene.Set( "door-7", "door", new { Open = true }, SceneAudience.EveryoneExcept( connectionId ) );
```

## Chat

Use an `IClient<Feature>Handler` alongside its scene feature for client
commands. `IClientChatHandler` validates incoming chat and delegates to
`IChatManager`. The hub supplies the authenticated name and translates
validation errors into SignalR errors.

Inject `IChatManager` to manage the latest 200 messages. Edits keep the message's
ID, sender, severity, and position. Editing or removing an unknown or expired
ID throws `KeyNotFoundException`.

```csharp
Guid id = chat.Add( "Server announcement" );
chat.Update( id, "Corrected announcement" );
chat.Remove( id );
```

## Players

The hub uses `IPlayerManager` to publish a public `player` object per connection
and remove it on disconnect. The scene ID is random. The data contains `name`
and `pingMs`, a client-reported estimate or `null` until measured.

## Ship blueprints

Inject `IShipBlueprintManager` and call `Attach(id, blueprint)` to publish a
public `shipBlueprint` snapshot. Attach again with the same ID to replace its
layout or style, or remove it through `ISceneState.Remove`. The snapshot contains
`width`, `height`, `style`, and three arrays of `{ column, row }` coordinates:
`floors`, `verticalWalls`, and `horizontalWalls`. Shared edges appear only once.
The style is a two-digit uppercase hexadecimal ID (`01` through `FF`) for a set
present in the client tile manifests. It belongs to the whole `ShipBlueprint`.

Inject [IBlueprintLoader](../Services/BlueprintLoader/IBlueprintLoader.cs) and
call `Load(path)` to read a blueprint definition
from disk. Store JSON files in [Assets/Blueprints](../Assets/Blueprints); the
server copies them to the build and publish output as ordinary files. In
Development, the server loads only [demo.json](../Assets/Blueprints/demo.json)
from that output directory. Startup fails if the file cannot be read or is
invalid.

Each file has a non-blank `id`, a `style`, and one `layout` array of strings.
For a `width` by `height` layout, use `2 * height + 1` rows of exactly
`2 * width + 1` ASCII characters. Keep leading and trailing spaces:

- `+` marks every grid vertex, whether or not a wall touches it.
- `X` marks a floor. A space in a cell center means no floor.
- `-` and `|` mark horizontal and vertical walls. A space in an edge slot
  means no wall.

The 3x3 demo ship has no center floor and walls around both perimeters. The
client draws blueprints centered on a dedicated PixiJS layer behind the UI at
2x scale with nearest-neighbor sampling, using the style in each snapshot.
See the [tile placement guide](../../client/public/images/tiles/README.md).
