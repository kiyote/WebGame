namespace WebGame.Server.Scene.Chat;

internal interface IClientChatHandler {
	void SendChatMessage( string message, string userName );
}
