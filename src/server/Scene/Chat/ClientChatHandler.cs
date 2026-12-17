using System.ComponentModel.DataAnnotations;

namespace WebGame.Server.Scene.Chat;

internal sealed class ClientChatHandler : IClientChatHandler {
	private readonly IChatManager _chat;

	public ClientChatHandler( IChatManager chat ) {
		_chat = chat;
	}

	public void SendChatMessage( string message, string userName ) {
		if( string.IsNullOrWhiteSpace( message ) || message.Length > 500 ) {
			throw new ValidationException( "Chat messages must contain non-whitespace text and be at most 500 characters." );
		}

		_ = _chat.Add( message, userName );
	}
}
