namespace WebGame.Server.Scene;

internal sealed class SceneNotifications : ISceneNotifications {
	private readonly ISceneState _scene;

	public SceneNotifications( ISceneState scene ) {
		_scene = scene;
	}

	public void Post( string id, string message ) {
		Post( id, message, default );
	}

	public void Post( string id, string message, SceneAudience audience ) {
		_scene.Set( id, "notification", new { Message = message }, audience );
	}
}
