namespace WebGame.Server.Scene;

internal interface ISceneState {
	void Set<T>( string id, string kind, T data );

	void Set<T>( string id, string kind, T data, SceneAudience audience );

	void Remove( string id );

	void RemoveConnectionObjects( string connectionId );

	IAsyncEnumerable<IReadOnlyList<SceneObject>> WatchAsync( string connectionId, CancellationToken cancellationToken );
}
