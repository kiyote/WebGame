using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;
using static WebGame.Server.Tests.TestSupport.HubTestClient;

namespace WebGame.Server.Tests.Hubs;

public sealed class AppHubTests {
	[Test]
	public async Task AppHub_RejectsUnauthenticatedNegotiation() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );

		using HttpResponseMessage response = await client.PostAsync( "/hubs/app/negotiate", content: null );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
	}

	[Test]
	public async Task AppHub_NegotiatesAConnectionWithWebSocketSupport() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		_ = await SignInAsync( client );

		using HttpResponseMessage response = await client.PostAsync( "/hubs/app/negotiate?negotiateVersion=1", content: null );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement negotiation = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.Multiple( () => {
			Assert.That( negotiation.GetProperty( "connectionToken" ).GetString(), Is.Not.Null.And.Not.Empty );
			Assert.That(
				negotiation.GetProperty( "availableTransports" ).EnumerateArray()
					.Select( transport => transport.GetProperty( "transport" ).GetString() ),
				Does.Contain( "WebSockets" ) );
		} );
	}

	[Test]
	public async Task AppHub_LogsConnectionsAndDisconnectionsAndNotifiesOnlyOtherGroupMembers() {
		using ConnectionLogProvider logs = new ConnectionLogProvider();
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureLogging( logging => logging.AddProvider( logs ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, firstId) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		await AssertNoClientNotificationAsync( first, cancellationToken );

		var (secondSocket, secondId) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "bob connected", cancellationToken );

		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "charlie connected", cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", "charlie connected", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );

		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( secondId, "SystemNotification", cancellationToken );

		var (fourthSocket, fourthId) = await ConnectAppHubAsync( application, "dana", cancellationToken );
		using WebSocket fourth = fourthSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "dana connected", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientConnected", "dana connected", cancellationToken );
		await AssertNoClientNotificationAsync( fourth, cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		await fourth.CloseAsync( WebSocketCloseStatus.NormalClosure, "Test disconnect", cancellationToken );
		await AssertClientNotificationAsync( first, "ClientDisconnected", "dana disconnected", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientDisconnected", "dana disconnected", cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		foreach( var (connectionId, userName) in new[] {
			(firstId, "alice"), (secondId, "bob"), (thirdId, "charlie"), (fourthId, "dana")
		} ) {
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( AppHub ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} connected as {userName}." ), Is.EqualTo( 1 ) );
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( SystemNotificationGroup ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} joined SystemNotifications as {userName}." ), Is.EqualTo( 1 ) );
		}
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( AppHub ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {fourthId} disconnected as dana." ), Is.EqualTo( 1 ) );
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( SystemNotificationGroup ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {fourthId} left SystemNotifications as dana." ), Is.EqualTo( 1 ) );
	}

	[Test]
	public async Task AppHub_BroadcastsUserAndServerChatOnlyToGroupMembers() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		var (secondSocket, _) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "bob connected", cancellationToken );
		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "charlie connected", cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", "charlie connected", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );
		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( thirdId, "SystemNotification", cancellationToken );

		const string emoticons = ":-)  :D\t;) :( :-p :O :/ :| :-| :'( <3";
		const string emojis = "\U0001F642  \U0001F603\t\U0001F609 \U0001F641 \U0001F61B \U0001F62E \U0001F615 \U0001F610 \U0001F610 \U0001F622 \u2764\uFE0F";
		string prefix = "Hello https://example.test/:)".PadRight( 499 - emoticons.Length, '!' ) + " ";
		string message = prefix + emoticons;
		string argument = JsonSerializer.Serialize( message );
		await SendHubMessageAsync( first,
			$$"""{"type":1,"invocationId":"chat","target":"SendChatMessage","arguments":[{{argument}}]}""",
			cancellationToken );
		await AssertChatMessageAsync( first, "alice", prefix + emojis, "normal", cancellationToken );
		await AssertChatMessageAsync( second, "alice", prefix + emojis, "normal", cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( first, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( completion.TryGetProperty( "error", out _ ), Is.False );
		} );

		ISystemNotificationGroup notifications = application.Services.GetRequiredService<ISystemNotificationGroup>();
		await notifications.BroadcastChatMessageAsync( "Server announcement :)" );
		await AssertChatMessageAsync( first, null, "Server announcement :)", "normal", cancellationToken );
		await AssertChatMessageAsync( second, null, "Server announcement :)", "normal", cancellationToken );
		await notifications.BroadcastChatMessageAsync( "Important announcement", ChatMessageSeverity.Important );
		await AssertChatMessageAsync( first, null, "Important announcement", "important", cancellationToken );
		await AssertChatMessageAsync( second, null, "Important announcement", "important", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );
	}

	[TestCase( 1, ' ' )]
	[TestCase( 501, 'a' )]
	public async Task AppHub_RejectsInvalidChatWithoutBroadcasting( int length, char character ) {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		var (socket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;

		string message = JsonSerializer.Serialize( new string( character, length ) );
		await SendHubMessageAsync( client,
			$$"""{"type":1,"invocationId":"chat","target":"SendChatMessage","arguments":[{{message}}]}""",
			cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( client, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( completion.GetProperty( "error" ).GetString(), Does.Contain( "Chat messages must" ) );
		} );
		await AssertNoClientNotificationAsync( client, cancellationToken );
	}

	private static async Task AssertClientNotificationAsync(
		WebSocket socket,
		string eventName,
		string message,
		CancellationToken cancellationToken
	) {
		JsonElement notification = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( notification.GetProperty( "type" ).GetInt32(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "target" ).GetString(), Is.EqualTo( eventName ) );
			Assert.That( notification.GetProperty( "arguments" ).GetArrayLength(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "arguments" )[ 0 ].GetString(), Is.EqualTo( message ) );
		} );
	}

	private sealed class ConnectionLogProvider : ILoggerProvider {
		public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

		public ILogger CreateLogger( string categoryName ) => new ConnectionLogger( categoryName, Entries );

		public void Dispose() {
		}

		private sealed class ConnectionLogger : ILogger {
			private readonly string _category;
			private readonly ConcurrentQueue<(string Category, LogLevel Level, string Message)> _entries;

			public ConnectionLogger(
				string category,
				ConcurrentQueue<(string Category, LogLevel Level, string Message)> entries
			) {
				_category = category;
				_entries = entries;
			}

			public IDisposable? BeginScope<TState>( TState state ) where TState : notnull => null;

			public bool IsEnabled( LogLevel logLevel ) => true;

			public void Log<TState>(
				LogLevel logLevel,
				EventId eventId,
				TState state,
				Exception? exception,
				Func<TState, Exception?, string> formatter
			) {
				_entries.Enqueue( (_category, logLevel, formatter( state, exception )) );
			}
		}
	}
}
