using Microsoft.AspNetCore.SignalR;

namespace WebGame.Server.Hubs;

internal sealed class HubExceptionLoggingFilter : IHubFilter {
	private readonly ILogger<HubExceptionLoggingFilter> _logger;

	public HubExceptionLoggingFilter( ILogger<HubExceptionLoggingFilter> logger ) {
		_logger = logger;
	}

	public async ValueTask<object?> InvokeMethodAsync(
		HubInvocationContext invocationContext,
		Func<HubInvocationContext, ValueTask<object?>> next
	) {
		HubCallerContext caller = invocationContext.Context;
		try {
			return await next( invocationContext );
		} catch( Exception exception ) when( ShouldLog( caller, exception ) ) {
			LogFailure( caller, invocationContext.HubMethodName, exception );
			throw;
		}
	}

	public Task OnConnectedAsync( HubLifetimeContext context, Func<HubLifetimeContext, Task> next ) {
		return LogLifetimeFailureAsync( context, next, nameof( OnConnectedAsync ) );
	}

	public Task OnDisconnectedAsync( HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next ) {
		return LogLifetimeFailureAsync( context, lifetime => next( lifetime, exception ), nameof( OnDisconnectedAsync ) );
	}

	private async Task LogLifetimeFailureAsync( HubLifetimeContext context, Func<HubLifetimeContext, Task> next, string operation ) {
		try {
			await next( context );
		} catch( Exception exception ) when( ShouldLog( context.Context, exception ) ) {
			LogFailure( context.Context, operation, exception );
			throw;
		}
	}

	private void LogFailure( HubCallerContext caller, string operation, Exception exception ) {
		LogLevel level = exception is HubException ? LogLevel.Error : LogLevel.Critical;
		_logger.HubOperationFailed( level, operation, caller.ConnectionId, exception );
	}

	private static bool ShouldLog( HubCallerContext caller, Exception exception ) {
		return exception is not OperationCanceledException || !caller.ConnectionAborted.IsCancellationRequested;
	}
}
