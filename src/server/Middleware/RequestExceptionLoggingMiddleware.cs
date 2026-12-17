namespace WebGame.Server.Middleware;

internal sealed class RequestExceptionLoggingMiddleware : IMiddleware {
	private readonly ILogger<RequestExceptionLoggingMiddleware> _logger;

	public RequestExceptionLoggingMiddleware( ILogger<RequestExceptionLoggingMiddleware> logger ) {
		_logger = logger;
	}

	public async Task InvokeAsync( HttpContext context, RequestDelegate next ) {
		try {
			await next( context );
		} catch( Exception exception ) when( exception is not OperationCanceledException || !context.RequestAborted.IsCancellationRequested ) {
			_logger.UnhandledRequestException( context.TraceIdentifier, exception );
			throw;
		}
	}
}
