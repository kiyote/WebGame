namespace WebGame.Server.Hubs;

internal static partial class AppHubLogMessages {
	[LoggerMessage(
		EventId = 0,
		Level = LogLevel.Information,
		Message = "Client {ConnectionId} connected."
	)]
	public static partial void ClientConnected(
		this ILogger logger,
		string connectionId
	);

	[LoggerMessage(
		EventId = 1,
		Level = LogLevel.Information,
		Message = "Client {ConnectionId} disconnected."
	)]
	public static partial void ClientDisconnected(
		this ILogger logger,
		string connectionId
	);
}
