using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests.Hubs;

public sealed class HubRateLimitFilterTests {
	[Test]
	public async Task HubInvocations_ShareAnExactRollingWindowAcrossConnections() {
		TestClock clock = new TestClock();
		HubRateLimitFilter filter = new HubRateLimitFilter( clock, NullLogger<HubRateLimitFilter>.Instance );
		using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
		using FirstHub hub = new FirstHub();
		HubInvocationContext first = CreateInvocation( services, hub, "player", "first" );
		HubInvocationContext second = CreateInvocation( services, hub, "player", "second" );

		Assert.That( await CallAsync( filter, first ), Is.EqualTo( "accepted" ) );
		clock.Timestamp = 500;
		for( int i = 0; i < 29; ++i ) {
			Assert.That( await CallAsync( filter, second ), Is.EqualTo( "accepted" ) );
		}

		clock.Timestamp = 999;
		await AssertRateLimitedAsync( filter, second );
		clock.Timestamp = 1000;
		Assert.That( await CallAsync( filter, second ), Is.EqualTo( "accepted" ) );
		await AssertRateLimitedAsync( filter, first );
	}

	[Test]
	public async Task HubInvocations_HaveSeparateQuotasPerUserAndHub() {
		HubRateLimitFilter filter = new HubRateLimitFilter( new TestClock(), NullLogger<HubRateLimitFilter>.Instance );
		using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
		using FirstHub firstHub = new FirstHub();
		using SecondHub secondHub = new SecondHub();
		HubInvocationContext first = CreateInvocation( services, firstHub, "player", "first" );
		for( int i = 0; i < 30; ++i ) {
			_ = await CallAsync( filter, first );
		}

		await AssertRateLimitedAsync( filter, first );
		Assert.That( await CallAsync( filter, CreateInvocation( services, firstHub, "other", "second" ) ), Is.EqualTo( "accepted" ) );
		Assert.That( await CallAsync( filter, CreateInvocation( services, secondHub, "player", "third" ) ), Is.EqualTo( "accepted" ) );
	}

	[Test]
	public async Task HubInvocations_NotifyOnlyTheCallerAtMostOncePerSecond() {
		TestClock clock = new TestClock();
		TestLogger logger = new TestLogger();
		HubRateLimitFilter filter = new HubRateLimitFilter( clock, logger );
		using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
		using FirstHub hub = new FirstHub();
		using FirstHub otherHub = new FirstHub();
		HubInvocationContext invocation = CreateInvocation( services, hub, "player", "first" );
		HubInvocationContext other = CreateInvocation( services, otherHub, "player", "second" );
		for( int i = 0; i < 30; ++i ) {
			_ = await CallAsync( filter, invocation );
		}

		await AssertRateLimitedAsync( filter, invocation );
		clock.Timestamp = 999;
		await AssertRateLimitedAsync( filter, invocation );
		Assert.That( hub.Caller.Notifications, Is.EqualTo( [ ("SlowDown", 1000) ] ) );
		Assert.That( otherHub.Caller.Notifications, Is.Empty );
		await AssertRateLimitedAsync( filter, other );
		Assert.That( otherHub.Caller.Notifications, Is.EqualTo( [ ("SlowDown", 1000) ] ) );

		clock.Timestamp = 1000;
		for( int i = 0; i < 30; ++i ) {
			_ = await CallAsync( filter, invocation );
		}
		await AssertRateLimitedAsync( filter, invocation );
		Assert.That( hub.Caller.Notifications, Is.EqualTo( [ ("SlowDown", 1000), ("SlowDown", 1000) ] ) );
		(LogLevel, string)[] expectedLogs = [
			(LogLevel.Information, "Sent SlowDown to client first; retry after 1000 ms."),
			(LogLevel.Information, "Sent SlowDown to client second; retry after 1000 ms."),
			(LogLevel.Information, "Sent SlowDown to client first; retry after 1000 ms.")
		];
		Assert.That( logger.Entries, Is.EqualTo( expectedLogs ) );
	}

	private static HubInvocationContext CreateInvocation(
		IServiceProvider services,
		Hub hub,
		string userId,
		string connectionId
	) {
		MethodInfo method = typeof( Hub ).GetMethod( nameof( Hub.OnConnectedAsync ) )
			?? throw new InvalidOperationException( "Expected a hub method." );
		return new HubInvocationContext( new TestCaller( userId, connectionId ), services, hub, method, [] );
	}

	private static async Task<object?> CallAsync( HubRateLimitFilter filter, HubInvocationContext invocation ) {
		return await filter.InvokeMethodAsync( invocation, _ => ValueTask.FromResult<object?>( "accepted" ) );
	}

	private static async Task AssertRateLimitedAsync( HubRateLimitFilter filter, HubInvocationContext invocation ) {
		object? result = await filter.InvokeMethodAsync( invocation, _ =>
			throw new AssertionException( "A rate-limited call must not reach the hub method." ) );
		JsonElement rejection = JsonSerializer.SerializeToElement( result, JsonSerializerOptions.Web );
		Assert.That( rejection.GetProperty( "ok" ).GetBoolean(), Is.False );
		Assert.That( rejection.GetProperty( "code" ).GetString(), Is.EqualTo( "rate_limited" ) );
		Assert.That( rejection.GetProperty( "retryAfterMs" ).GetInt32(), Is.EqualTo( 1000 ) );
	}

	private sealed class FirstHub : TestHub;
	private sealed class SecondHub : TestHub;

	private sealed class TestLogger : ILogger<HubRateLimitFilter> {
		public List<(LogLevel, string)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>( TState state ) where TState : notnull {
			return null;
		}

		public bool IsEnabled( LogLevel logLevel ) {
			return true;
		}

		public void Log<TState>(
			LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter
		) {
			Entries.Add( (logLevel, formatter( state, exception )) );
		}
	}

	private abstract class TestHub : Hub {
		protected TestHub() {
			Clients = new TestClients( Caller );
		}

		public TestClient Caller { get; } = new TestClient();
	}

	private sealed class TestClients : IHubCallerClients {
		public TestClients( TestClient caller ) {
			Caller = caller;
		}

		public ISingleClientProxy Caller { get; }
		IClientProxy IHubCallerClients<IClientProxy>.Caller => Caller;
		public IClientProxy All => throw new NotSupportedException();
		public IClientProxy Others => throw new NotSupportedException();
		public IClientProxy AllExcept( IReadOnlyList<string> excludedConnectionIds ) {
			throw new NotSupportedException();
		}

		public ISingleClientProxy Client( string connectionId ) {
			throw new NotSupportedException();
		}

		IClientProxy IHubClients<IClientProxy>.Client( string connectionId ) {
			throw new NotSupportedException();
		}

		public IClientProxy Clients( IReadOnlyList<string> connectionIds ) {
			throw new NotSupportedException();
		}

		public IClientProxy Group( string groupName ) {
			throw new NotSupportedException();
		}

		public IClientProxy Groups( IReadOnlyList<string> groupNames ) {
			throw new NotSupportedException();
		}

		public IClientProxy GroupExcept( string groupName, IReadOnlyList<string> excludedConnectionIds ) {
			throw new NotSupportedException();
		}

		public IClientProxy OthersInGroup( string groupName ) {
			throw new NotSupportedException();
		}

		public IClientProxy User( string userId ) {
			throw new NotSupportedException();
		}

		public IClientProxy Users( IReadOnlyList<string> userIds ) {
			throw new NotSupportedException();
		}
	}

	private sealed class TestClient : ISingleClientProxy {
		public List<(string Method, int Delay)> Notifications { get; } = [];

		public Task SendCoreAsync( string method, object?[] args, CancellationToken cancellationToken ) {
			if( args is not [ int delay ] ) {
				throw new AssertionException( "Expected one integer retry delay." );
			}
			Notifications.Add( (method, delay) );
			return Task.CompletedTask;
		}

		public Task<T> InvokeCoreAsync<T>( string method, object?[] args, CancellationToken cancellationToken ) {
			throw new NotSupportedException();
		}
	}

	private sealed class TestClock : TimeProvider {
		public long Timestamp { get; set; }
		public override long TimestampFrequency => 1000;
		public override long GetTimestamp() {
			return Timestamp;
		}
	}

	private sealed class TestCaller : HubCallerContext {
		public TestCaller( string userId, string connectionId ) {
			ConnectionId = connectionId;
			UserIdentifier = userId;
		}

		public override string ConnectionId { get; }
		public override string UserIdentifier { get; }
		public override ClaimsPrincipal? User => null;
		public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
		public override IFeatureCollection Features { get; } = new FeatureCollection();
		public override CancellationToken ConnectionAborted => CancellationToken.None;
		public override void Abort() {
			throw new NotSupportedException();
		}
	}
}
