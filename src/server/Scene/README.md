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
