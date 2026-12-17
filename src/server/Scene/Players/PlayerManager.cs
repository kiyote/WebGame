namespace WebGame.Server.Scene.Players;

internal sealed class PlayerManager : IPlayerManager {
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Player> _connected = [ with( StringComparer.Ordinal ) ];
	private readonly ISceneState _scene;

	public PlayerManager( ISceneState scene ) {
		_scene = scene;
	}

	public void Connect( string connectionId, string name ) {
		lock( _gate ) {
			Player player = new( $"player:{Guid.NewGuid():N}", name, null );
			_connected.Add( connectionId, player );
			Publish( player );
		}
	}

	public void Disconnect( string connectionId ) {
		lock( _gate ) {
			if( _connected.Remove( connectionId, out Player? player ) ) {
				_scene.Remove( player.Id );
			}
		}
	}

	public void SetPing( string connectionId, int pingMs ) {
		lock( _gate ) {
			if( _connected.TryGetValue( connectionId, out Player? player ) && player.PingMs != pingMs ) {
				Player updated = player with { PingMs = pingMs };
				_connected[ connectionId ] = updated;
				Publish( updated );
			}
		}
	}

	private void Publish( Player player ) {
		_scene.Set( player.Id, "player", new { Name = player.Name, PingMs = player.PingMs } );
	}

	private sealed record Player( string Id, string Name, int? PingMs );
}
