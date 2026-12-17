namespace WebGame.Server.Scene;

internal interface ISceneNotifications {
	void Post( string id, string message );

	void Post( string id, string message, SceneAudience audience );
}
