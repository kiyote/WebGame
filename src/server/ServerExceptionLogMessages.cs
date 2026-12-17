namespace WebGame.Server;

internal static partial class ServerExceptionLogMessages {
	[LoggerMessage( Level = LogLevel.Critical, Message = "Unhandled server host exception." )]
	public static partial void UnhandledHostException( this ILogger logger, Exception exception );

	[LoggerMessage( Level = LogLevel.Critical, Message = "Unhandled HTTP request exception for trace {TraceId}." )]
	public static partial void UnhandledRequestException( this ILogger logger, string traceId, Exception exception );

	[LoggerMessage( Message = "Hub operation {Operation} failed for connection {ConnectionId}." )]
	public static partial void HubOperationFailed(
		this ILogger logger, LogLevel level, string operation, string connectionId, Exception exception );

	[LoggerMessage( Level = LogLevel.Error, Message = "Development credentials do not exist; using an empty credential store." )]
	public static partial void MissingDevelopmentCredentials( this ILogger logger, Exception exception );
}
