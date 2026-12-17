namespace WebGame.Server.Scene.Players;

internal interface IPlayerManager {
	void Connect( string connectionId, string name );

	void Disconnect( string connectionId );

	void SetPing( string connectionId, int pingMs );
}
