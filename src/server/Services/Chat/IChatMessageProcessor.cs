namespace WebGame.Server.Services.Chat;

internal interface IChatMessageProcessor {
	string Process( string message );
}
