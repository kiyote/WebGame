using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebGame.Server.Hubs;
using WebGame.Server.Scene;
using WebGame.Server.Scene.Chat;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;
using static WebGame.Server.Tests.TestSupport.HubTestClient;

namespace WebGame.Server.Tests.Hubs;

public sealed class AppHubTests {
	private const string DemoBlueprintId = "shipBlueprint:demo";

	[Test]
	public async Task AppHub_StreamsDemoBlueprintWithFloorsAndUniqueSharedEdges() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		(WebSocket socket, _) = await ConnectAppHubAsync( application, "alice", timeout.Token );
		using( socket ) {
			JsonElement scene = await StartSceneAsync( socket, timeout.Token );
			JsonElement blueprint = scene.EnumerateArray()
				.Single( item => item.GetProperty( "kind" ).GetString() == "shipBlueprint" );
			JsonElement data = blueprint.GetProperty( "data" );
			Assert.Multiple( () => {
				Assert.That( blueprint.GetProperty( "id" ).GetString(), Is.EqualTo( DemoBlueprintId ) );
				Assert.That( data.GetProperty( "width" ).GetInt32(), Is.EqualTo( 3 ) );
				Assert.That( data.GetProperty( "height" ).GetInt32(), Is.EqualTo( 3 ) );
				Assert.That( data.GetProperty( "style" ).GetString(), Is.EqualTo( "03" ) );
				Assert.That( ReadGridPoints( data, "floors" ),
					Is.EquivalentTo( new[] { (0, 0), (1, 0), (2, 0), (0, 1), (2, 1), (0, 2), (1, 2), (2, 2) } ) );
				Assert.That( ReadGridPoints( data, "verticalWalls" ),
					Is.EquivalentTo( new[] { (0, 0), (0, 1), (0, 2), (3, 0), (3, 1), (3, 2), (1, 1), (2, 1) } ) );
				Assert.That( ReadGridPoints( data, "horizontalWalls" ),
					Is.EquivalentTo( new[] { (0, 0), (1, 0), (2, 0), (0, 3), (1, 3), (2, 3), (1, 1), (1, 2) } ) );
			} );
		}
	}

	private static IEnumerable<(int Column, int Row)> ReadGridPoints( JsonElement data, string property ) {
		return data.GetProperty( property ).EnumerateArray().Select( point =>
			(point.GetProperty( "column" ).GetInt32(), point.GetProperty( "row" ).GetInt32()) );
	}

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
	public async Task AppHub_StreamsRosterAndReportedPingToAllConnections() {
		using ConnectionLogProvider logs = new ConnectionLogProvider();
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureLogging( logging => logging.AddProvider( logs ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		(WebSocket? firstSocket, string? firstId) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		JsonElement firstView = await StartSceneAsync( first, cancellationToken );
		AssertPlayers( firstView, "alice" );
		string aliceId = PlayerId( firstView, "alice" );

		(WebSocket? secondSocket, string? secondId) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		JsonElement joined = await ReceiveSceneAsync( first, cancellationToken );
		JsonElement secondView = await StartSceneAsync( second, cancellationToken );
		AssertPlayers( joined, "alice", "bob" );
		AssertPlayers( secondView, "alice", "bob" );
		string bobId = PlayerId( joined, "bob" );
		Assert.Multiple( () => {
			Assert.That( aliceId, Does.StartWith( "player:" ).And.Not.Contain( firstId ) );
			Assert.That( bobId, Is.Not.EqualTo( aliceId ).And.Not.Contain( secondId ) );
			Assert.That( PlayerId( secondView, "bob" ), Is.EqualTo( bobId ) );
			Assert.That( PlayerData( joined, "bob" ).GetProperty( "pingMs" ).ValueKind, Is.EqualTo( JsonValueKind.Null ) );
			Assert.That( PlayerData( joined, "bob" ).TryGetProperty( "connectionId", out _ ), Is.False );
		} );

		await SendHubMessageAsync( second,
			"""{"type":1,"invocationId":"invalid-ping","target":"Ping","arguments":[-1]}""", cancellationToken );
		JsonElement rejected = await ReceiveHubMessageAsync( second, cancellationToken );
		Assert.That( rejected.GetProperty( "error" ).GetString(), Does.Contain( "Reported ping" ) );
		await SendHubMessageAsync( second, """{"type":1,"target":"Ping","arguments":[42]}""", cancellationToken );
		JsonElement measured = await ReceiveSceneAsync( first, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( PlayerId( measured, "bob" ), Is.EqualTo( bobId ) );
			Assert.That( PlayerData( measured, "bob" ).GetProperty( "pingMs" ).GetInt32(), Is.EqualTo( 42 ) );
			Assert.That( PlayerData( measured, "alice" ).GetProperty( "pingMs" ).ValueKind, Is.EqualTo( JsonValueKind.Null ) );
		} );

		await second.CloseAsync( WebSocketCloseStatus.NormalClosure, "Test disconnect", cancellationToken );
		AssertPlayers( await ReceiveSceneAsync( first, cancellationToken ), "alice" );

		foreach( (string connectionId, string userName) in new[] { (firstId, "alice"), (secondId, "bob") } ) {
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( AppHub ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} connected as {userName}." ), Is.EqualTo( 1 ) );
		}
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( AppHub ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {secondId} disconnected as bob." ), Is.EqualTo( 1 ) );
	}

	[Test]
	public async Task AppHub_StreamsUserAndServerChatOnlyToSubscribers() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		(WebSocket? firstSocket, string _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		_ = await StartSceneAsync( first, cancellationToken );
		(WebSocket? secondSocket, string _) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		_ = await StartSceneAsync( second, cancellationToken );
		AssertPlayers( await ReceiveSceneAsync( first, cancellationToken ), "alice", "bob" );
		(WebSocket? thirdSocket, string _) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		AssertPlayers( await ReceiveSceneAsync( first, cancellationToken ), "alice", "bob", "charlie" );
		AssertPlayers( await ReceiveSceneAsync( second, cancellationToken ), "alice", "bob", "charlie" );

		const string emoticons = ":-)  :D\t;) :( :-p :O :/ :| :-| :'( <3";
		const string emojis = "\U0001F642  \U0001F603\t\U0001F609 \U0001F641 \U0001F61B \U0001F62E \U0001F615 \U0001F610 \U0001F610 \U0001F622 \u2764\uFE0F";
		string prefix = "Hello https://example.test/:)".PadRight( 499 - emoticons.Length, '!' ) + " ";
		string message = prefix + emoticons;
		string argument = JsonSerializer.Serialize( message );
		await SendHubMessageAsync( first,
			$$"""{"type":1,"target":"SendChatMessage","arguments":[{{argument}}]}""",
			cancellationToken );
		await AssertChatMessageAsync( first, "alice", prefix + emojis, "normal", cancellationToken );
		await AssertChatMessageAsync( second, "alice", prefix + emojis, "normal", cancellationToken );
		IChatManager chat = application.Services.GetRequiredService<IChatManager>();
		_ = chat.Add( "Server announcement :)" );
		await AssertChatMessageAsync( first, null, "Server announcement :)", "normal", cancellationToken );
		await AssertChatMessageAsync( second, null, "Server announcement :)", "normal", cancellationToken );
		_ = chat.Add( "Important announcement", ChatMessageSeverity.Important );
		await AssertChatMessageAsync( first, null, "Important announcement", "important", cancellationToken );
		await AssertChatMessageAsync( second, null, "Important announcement", "important", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );
	}

	[TestCase( 1, ' ', LogLevel.Error )]
	[TestCase( 501, 'a', LogLevel.Error )]
	[TestCase( 1, 'a', LogLevel.Critical )]
	public async Task AppHub_LogsChatFailureWithoutBroadcasting( int length, char character, LogLevel expectedLevel ) {
		using ConnectionLogProvider logs = new ConnectionLogProvider();
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder( builder => {
			_ = builder.ConfigureLogging( logging => logging.AddProvider( logs ) );
			if( expectedLevel == LogLevel.Critical ) {
				_ = builder.ConfigureServices( services => services.AddSingleton<IClientChatHandler, FailingChatHandler>() );
			}
		} );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		(WebSocket? socket, string connectionId) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;
		_ = await StartSceneAsync( client, cancellationToken );

		string message = JsonSerializer.Serialize( new string( character, length ) );
		await SendHubMessageAsync( client,
			$$"""{"type":1,"invocationId":"chat","target":"SendChatMessage","arguments":[{{message}}]}""",
			cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( client, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( completion.GetProperty( "error" ).GetString(), expectedLevel == LogLevel.Error
				? Does.Contain( "Chat messages must" )
				: Does.Not.Contain( "Internal chat failure." ) );
			Assert.That( logs.Entries
				.Where( entry => entry.Category == typeof( HubExceptionLoggingFilter ).FullName )
				.Select( entry => (entry.Level, entry.Message) ).Single(),
				Is.EqualTo( (expectedLevel, $"Hub operation SendChatMessage failed for connection {connectionId}.") ) );
		} );
		await AssertNoClientNotificationAsync( client, cancellationToken );
	}

	[Test]
	public async Task AppHub_SnapshotsReflectPerConnectionVisibilityAndRemoval() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken token = timeout.Token;
		(WebSocket? firstSocket, string? firstId) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket first = firstSocket;
		(WebSocket? secondSocket, string? secondId) = await ConnectAppHubAsync( application, "bob", token );
		using WebSocket second = secondSocket;
		await AssertNoClientNotificationAsync( second, token );

		ISceneState scene = application.Services.GetRequiredService<ISceneState>();
		scene.Set( "door", "prop", new { Open = false } );
		application.Services.GetRequiredService<ISceneNotifications>().Post( "private", "Only Alice", SceneAudience.Only( firstId ) );
		string[] initialFirst = [ DemoBlueprintId, "door", "private" ];
		string[] remainingFirst = [ DemoBlueprintId, "private" ];
		string[] withDoor = [ DemoBlueprintId, "door" ];
		string[] onlyBlueprint = [ DemoBlueprintId ];
		Assert.That( SceneIds( await StartSceneAsync( first, token ) ), Is.EquivalentTo( initialFirst ) );
		Assert.That( SceneIds( await StartSceneAsync( second, token ) ), Is.EquivalentTo( withDoor ) );

		scene.Set( "door", "prop", new { Open = true }, SceneAudience.Only( secondId ) );
		Assert.That( SceneIds( await ReceiveSceneAsync( first, token ) ), Is.EquivalentTo( remainingFirst ) );
		JsonElement secondView = await ReceiveSceneAsync( second, token );
		Assert.That( SceneIds( secondView ), Is.EquivalentTo( withDoor ) );
		Assert.That( secondView.EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "door" )
			.GetProperty( "data" ).GetProperty( "open" ).GetBoolean(), Is.True );

		scene.Remove( "door" );
		Assert.That( SceneIds( await ReceiveSceneAsync( second, token ) ), Is.EqualTo( onlyBlueprint ) );
		await AssertNoClientNotificationAsync( first, token );

		await first.CloseAsync( WebSocketCloseStatus.NormalClosure, "Reconnect", token );
		AssertPlayers( await ReceiveSceneAsync( second, token ), "bob" );
		await using IAsyncEnumerator<IReadOnlyList<SceneObject>> oldView = scene.WatchAsync( firstId, token ).GetAsyncEnumerator();
		Assert.That( await oldView.MoveNextAsync(), Is.True );
		Assert.That( oldView.Current.Select( item => item.Id ), Does.Not.Contain( "private" ) );
		(WebSocket? reconnectedSocket, string _) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket reconnected = reconnectedSocket;
		JsonElement reconnectedView = await StartSceneAsync( reconnected, token );
		AssertPlayers( reconnectedView, "alice", "bob" );
		Assert.That( SceneIds( reconnectedView ), Is.EqualTo( onlyBlueprint ) );
	}

	private static IEnumerable<string?> SceneIds( JsonElement snapshot ) {
		return snapshot.EnumerateArray().Where( item => item.GetProperty( "kind" ).GetString() != "player" )
			.Select( item => item.GetProperty( "id" ).GetString() );
	}

	private static void AssertPlayers( JsonElement snapshot, params string[] names ) {
		Assert.That( Players( snapshot ).Select( item => item.GetProperty( "data" ).GetProperty( "name" ).GetString() ),
			Is.EquivalentTo( names ) );
	}

	private static IEnumerable<JsonElement> Players( JsonElement snapshot ) {
		return snapshot.EnumerateArray().Where( item => item.GetProperty( "kind" ).GetString() == "player" );
	}

	private static JsonElement FindPlayer( JsonElement snapshot, string name ) {
		return Players( snapshot ).Single( item => item.GetProperty( "data" ).GetProperty( "name" ).GetString() == name );
	}

	private static string PlayerId( JsonElement snapshot, string name ) {
		return FindPlayer( snapshot, name ).GetProperty( "id" ).GetString()!;
	}

	private static JsonElement PlayerData( JsonElement snapshot, string name ) {
		return FindPlayer( snapshot, name ).GetProperty( "data" );
	}

	private sealed class FailingChatHandler : IClientChatHandler {
		public void SendChatMessage( string message, string userName ) {
			throw new InvalidOperationException( "Internal chat failure." );
		}
	}

	private sealed class ConnectionLogProvider : ILoggerProvider {
		public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

		public ILogger CreateLogger( string categoryName ) {
			return new ConnectionLogger( categoryName, Entries );
		}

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

			public IDisposable? BeginScope<TState>( TState state ) where TState : notnull {
				return null;
			}

			public bool IsEnabled( LogLevel logLevel ) {
				return true;
			}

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
