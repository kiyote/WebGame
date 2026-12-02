namespace WebGame.Server.Groups;

internal static partial class SystemNotificationGroupLogMessages {
	[LoggerMessage(
		EventId = 0,
		Level = LogLevel.Information,
		Message = "Client {ConnectionId} joined SystemNotifications as {UserName}."
	)]
	public static partial void ClientJoined(
		this ILogger logger,
		string connectionId,
		string userName
	);

	[LoggerMessage(
		EventId = 1,
		Level = LogLevel.Information,
		Message = "Client {ConnectionId} left SystemNotifications as {UserName}."
	)]
	public static partial void ClientLeft(
		this ILogger logger,
		string connectionId,
		string userName
	);
}
