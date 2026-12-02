using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests;

public sealed class ServerEndpointTests {
	[Test]
	public async Task Health_ReturnsHealthyStatus() {
		await using WebApplicationFactory<Program> application = new WebApplicationFactory<Program>();
		using HttpClient client = application.CreateClient();

		using HttpResponseMessage response = await client.GetAsync( "/api/health" );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement health = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.That( health.GetProperty( "status" ).GetString(), Is.EqualTo( "ok" ) );
	}

	[Test]
	public async Task AppHub_NegotiatesAConnectionWithWebSocketSupport() {
		await using WebApplicationFactory<Program> application = new WebApplicationFactory<Program>();
		using HttpClient client = application.CreateClient();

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
		await using WebApplicationFactory<Program> application = new WebApplicationFactory<Program>()
			.WithWebHostBuilder( builder => builder.ConfigureLogging( logging => logging.AddProvider( logs ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, firstId) = await ConnectAppHubAsync( application, cancellationToken );
		using WebSocket first = firstSocket;
		await AssertNoClientNotificationAsync( first, cancellationToken );

		var (secondSocket, secondId) = await ConnectAppHubAsync( application, cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", secondId, cancellationToken );

		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", thirdId, cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", thirdId, cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );

		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( secondId, "SystemNotification", cancellationToken );

		var (fourthSocket, fourthId) = await ConnectAppHubAsync( application, cancellationToken );
		using WebSocket fourth = fourthSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", fourthId, cancellationToken );
		await AssertClientNotificationAsync( third, "ClientConnected", fourthId, cancellationToken );
		await AssertNoClientNotificationAsync( fourth, cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		await fourth.CloseAsync( WebSocketCloseStatus.NormalClosure, "Test disconnect", cancellationToken );
		await AssertClientNotificationAsync( first, "ClientDisconnected", fourthId, cancellationToken );
		await AssertClientNotificationAsync( third, "ClientDisconnected", fourthId, cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		foreach( string connectionId in new[] { firstId, secondId, thirdId, fourthId } ) {
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( SystemNotificationGroup ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} connected." ), Is.EqualTo( 1 ) );
		}
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( SystemNotificationGroup ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {fourthId} disconnected." ), Is.EqualTo( 1 ) );
	}

	private static async Task<(WebSocket Socket, string ConnectionId)> ConnectAppHubAsync(
		WebApplicationFactory<Program> application,
		CancellationToken cancellationToken
	) {
		using HttpClient client = application.CreateClient();
		using HttpResponseMessage response = await client.PostAsync(
			"/hubs/app/negotiate?negotiateVersion=1", content: null, cancellationToken );
		response.EnsureSuccessStatusCode();
		JsonElement negotiation = await response.Content.ReadFromJsonAsync<JsonElement>( cancellationToken );
		string connectionId = negotiation.GetProperty( "connectionId" ).GetString()!;
		string connectionToken = negotiation.GetProperty( "connectionToken" ).GetString()!;

		WebSocket socket = await application.Server.CreateWebSocketClient().ConnectAsync(
			new Uri( $"ws://localhost/hubs/app?id={Uri.EscapeDataString( connectionToken )}" ), cancellationToken );
		try {
			await SendHubMessageAsync( socket, """{"protocol":"json","version":1}""", cancellationToken );
			JsonElement handshake = await ReceiveHubMessageAsync( socket, cancellationToken );
			Assert.That( handshake.EnumerateObject().Count(), Is.Zero );
			return (socket, connectionId);
		} catch {
			socket.Dispose();
			throw;
		}
	}

	private static async Task AssertClientNotificationAsync(
		WebSocket socket,
		string eventName,
		string connectionId,
		CancellationToken cancellationToken
	) {
		JsonElement notification = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( notification.GetProperty( "type" ).GetInt32(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "target" ).GetString(), Is.EqualTo( eventName ) );
			Assert.That( notification.GetProperty( "arguments" ).GetArrayLength(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "arguments" )[0].GetString(), Is.EqualTo( connectionId ) );
		} );
	}

	private static async Task AssertNoClientNotificationAsync(
		WebSocket socket,
		CancellationToken cancellationToken
	) {
		// A completion acts as a barrier after OnConnectedAsync, avoiding a timeout-based absence check.
		await SendHubMessageAsync( socket,
			"""{"type":1,"invocationId":"probe","target":"NonexistentMethod","arguments":[]}""", cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "probe" ) );
		} );
	}

	private static async Task SendHubMessageAsync(
		WebSocket socket,
		string message,
		CancellationToken cancellationToken
	) {
		await socket.SendAsync( Encoding.UTF8.GetBytes( message + '\u001e' ).AsMemory(),
			WebSocketMessageType.Text, endOfMessage: true, cancellationToken );
	}

	private static async Task<JsonElement> ReceiveHubMessageAsync(
		WebSocket socket,
		CancellationToken cancellationToken
	) {
		using MemoryStream message = new MemoryStream();
		byte[] buffer = new byte[4096];
		ValueWebSocketReceiveResult result;
		do {
			result = await socket.ReceiveAsync( buffer.AsMemory(), cancellationToken );
			Assert.That( result.MessageType, Is.EqualTo( WebSocketMessageType.Text ) );
			message.Write( buffer, 0, result.Count );
		} while( !result.EndOfMessage );

		using JsonDocument document = JsonDocument.Parse(
			Encoding.UTF8.GetString( message.ToArray() ).TrimEnd( '\u001e' ) );
		return document.RootElement.Clone();
	}

	private sealed class ConnectionLogProvider : ILoggerProvider {
		public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

		public ILogger CreateLogger( string categoryName ) => new ConnectionLogger( categoryName, Entries );

		public void Dispose() {
		}

		private sealed class ConnectionLogger(
			string category,
			ConcurrentQueue<(string Category, LogLevel Level, string Message)> entries
		) : ILogger {
			public IDisposable? BeginScope<TState>( TState state ) where TState : notnull => null;

			public bool IsEnabled( LogLevel logLevel ) => true;

			public void Log<TState>(
				LogLevel logLevel,
				EventId eventId,
				TState state,
				Exception? exception,
				Func<TState, Exception?, string> formatter
			) {
				entries.Enqueue( (category, logLevel, formatter( state, exception )) );
			}
		}
	}
}
