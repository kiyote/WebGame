using Microsoft.AspNetCore.SignalR;

namespace WebGame.Server.Hubs;

internal sealed class HubRateLimitFilter(
	TimeProvider timeProvider
) : IHubFilter {
	private const int InvocationLimit = 30;
	private const int WindowMilliseconds = 1000;
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds( WindowMilliseconds );
	private static readonly RateLimitRejection _rejection = new( false, "rate_limited", WindowMilliseconds );
	private static readonly object _lastNotificationKey = new object();
	private readonly Lock _gate = new Lock();
	private readonly Queue<((Type Hub, string UserId) Key, long Timestamp)> _admissions = new();
	private readonly Dictionary<(Type Hub, string UserId), int> _counts = [];

	public ValueTask<object?> InvokeMethodAsync(
		HubInvocationContext invocationContext,
		Func<HubInvocationContext, ValueTask<object?>> next
	) {
		string? userId = invocationContext.Context.UserIdentifier;
		if( string.IsNullOrWhiteSpace( userId ) ) {
			throw new HubException( "An authenticated user ID is required to call hub methods." );
		}

		(Type Hub, string UserId) key = (invocationContext.Hub.GetType(), userId);
		bool admitted;
		bool notifyCaller = false;
		lock( _gate ) {
			long now = timeProvider.GetTimestamp();
			// Expire admissions in time order, including those from users who have disconnected.
			while( _admissions.TryPeek( out ((Type Hub, string UserId) Key, long Timestamp) admission )
				&& timeProvider.GetElapsedTime( admission.Timestamp, now ) >= _window
			) {
				_ = _admissions.Dequeue();
				int remaining = _counts[ admission.Key ] - 1;
				if( remaining == 0 ) {
					_ = _counts.Remove( admission.Key );
				} else {
					_counts[ admission.Key ] = remaining;
				}
			}

			int count = _counts.GetValueOrDefault( key );
			admitted = count < InvocationLimit;
			if( admitted ) {
				_counts[ key ] = count + 1;
				_admissions.Enqueue( (key, now) );
			} else {
				IDictionary<object, object?> items = invocationContext.Context.Items;
				if( !items.TryGetValue( _lastNotificationKey, out object? lastNotification )
					|| ( lastNotification is long timestamp && timeProvider.GetElapsedTime( timestamp, now ) >= _window )
				) {
					items[ _lastNotificationKey ] = now;
					notifyCaller = true;
				}
			}
		}

		if( admitted ) {
			return next( invocationContext );
		}

		return notifyCaller
			? NotifyCallerAsync( invocationContext )
			: ValueTask.FromResult<object?>( _rejection );
	}

	private static async ValueTask<object?> NotifyCallerAsync(
		HubInvocationContext invocationContext
	) {
		await invocationContext.Hub.Clients.Caller.SendAsync(
			"SlowDown", _rejection.RetryAfterMs, invocationContext.Context.ConnectionAborted );
		return _rejection;
	}

	private sealed record RateLimitRejection(
		bool Ok,
		string Code,
		int RetryAfterMs
	);
}
