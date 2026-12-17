namespace WebGame.Server.Scene.Chat;

internal interface IChatManager {
	Guid Add( string message, string userName );

	Guid Add( string message );

	Guid Add( string message, ChatMessageSeverity severity );

	void Update( Guid id, string message );

	void Remove( Guid id );
}
