namespace WebGame.Server.Hubs;

internal static partial class HubRateLimitFilterLogMessages {
	[LoggerMessage(
		EventId = 0,
		Level = LogLevel.Warning,
		Message = "Sent SlowDown to client {ConnectionId}; retry after {RetryAfterMs} ms."
	)]
	public static partial void ClientNotifiedToSlowDown( this ILogger logger, string connectionId, int retryAfterMs );
}
