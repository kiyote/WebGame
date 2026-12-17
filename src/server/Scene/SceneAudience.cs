namespace WebGame.Server.Scene;

internal readonly record struct SceneAudience {
	private SceneAudience( string connectionId, bool excluded ) {
		ArgumentException.ThrowIfNullOrWhiteSpace( connectionId );
		ConnectionId = connectionId;
		Excluded = excluded;
	}

	private string? ConnectionId { get; }
	private bool Excluded { get; }

	public static SceneAudience Only( string connectionId ) {
		return new( connectionId, excluded: false );
	}

	public static SceneAudience EveryoneExcept( string connectionId ) {
		return new( connectionId, excluded: true );
	}

	public bool Includes( string connectionId ) {
		if( ConnectionId is null ) {
			return true;
		}
		return Excluded ? ConnectionId != connectionId : ConnectionId == connectionId;
	}

	public bool IsOnly( string connectionId ) {
		return !Excluded && ConnectionId == connectionId;
	}
}
