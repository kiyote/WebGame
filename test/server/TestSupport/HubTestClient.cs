using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using WebGame.Server.Hubs;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;

namespace WebGame.Server.Tests.TestSupport;

internal static class HubTestClient {
	private static readonly ConditionalWeakTable<WebSocket, Queue<JsonElement>> _pendingHubMessages = [];

	internal static async Task<(WebSocket Socket, string ConnectionId)> ConnectAppHubAsync(
		WebApplicationFactory<AppHub> application,
		string userName,
		CancellationToken cancellationToken
	) {
		using HttpClient client = CreateBrowserClient( application );
		string cookie = await SignInAsync( client, userName, cancellationToken );
		using HttpResponseMessage response = await client.PostAsync(
			"/hubs/app/negotiate?negotiateVersion=1", content: null, cancellationToken );
		_ = response.EnsureSuccessStatusCode();
		JsonElement negotiation = await response.Content.ReadFromJsonAsync<JsonElement>( cancellationToken );
		string connectionId = negotiation.GetProperty( "connectionId" ).GetString()!;
		string connectionToken = negotiation.GetProperty( "connectionToken" ).GetString()!;

		WebSocketClient webSocketClient = application.Server.CreateWebSocketClient();
		webSocketClient.ConfigureRequest = request => request.Headers.Cookie = cookie;
		WebSocket socket = await webSocketClient.ConnectAsync(
			new Uri( $"wss://localhost/hubs/app?id={Uri.EscapeDataString( connectionToken )}" ), cancellationToken );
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

	internal static async Task AssertChatMessageAsync(
		WebSocket socket,
		string? sender,
		string message,
		string severity,
		CancellationToken cancellationToken
	) {
		JsonElement snapshot = await ReceiveSceneAsync( socket, cancellationToken );
		JsonElement chat = snapshot.EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "chat" );
		JsonElement messages = chat.GetProperty( "data" );
		JsonElement payload = messages[ messages.GetArrayLength() - 1 ];
		Assert.Multiple( () => {
			Assert.That( chat.GetProperty( "kind" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( payload.GetProperty( "sender" ).GetString(), Is.EqualTo( sender ) );
			Assert.That( payload.GetProperty( "message" ).GetString(), Is.EqualTo( message ) );
			Assert.That( payload.GetProperty( "severity" ).GetString(), Is.EqualTo( severity ) );
		} );
	}

	internal static async Task<JsonElement> StartSceneAsync( WebSocket socket, CancellationToken cancellationToken ) {
		await SendHubMessageAsync( socket,
			"""{"type":4,"invocationId":"scene","target":"WatchScene","arguments":[]}""", cancellationToken );
		return await ReceiveSceneAsync( socket, cancellationToken );
	}

	internal static async Task<JsonElement> ReceiveSceneAsync( WebSocket socket, CancellationToken cancellationToken ) {
		JsonElement item = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( item.GetProperty( "type" ).GetInt32(), Is.EqualTo( 2 ) );
			Assert.That( item.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "scene" ) );
		} );
		return item.GetProperty( "item" );
	}

	internal static async Task AssertNoClientNotificationAsync(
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

	internal static async Task SendHubMessageAsync(
		WebSocket socket,
		string message,
		CancellationToken cancellationToken
	) {
		await socket.SendAsync( Encoding.UTF8.GetBytes( message + '\u001e' ).AsMemory(),
			WebSocketMessageType.Text, endOfMessage: true, cancellationToken );
	}

	internal static async Task<JsonElement> ReceiveHubMessageAsync(
		WebSocket socket,
		CancellationToken cancellationToken
	) {
		Queue<JsonElement> pending = _pendingHubMessages.GetOrCreateValue( socket );
		if( pending.TryDequeue( out JsonElement next ) ) {
			return next;
		}

		using MemoryStream message = new MemoryStream();
		byte[] buffer = new byte[ 4096 ];
		ValueWebSocketReceiveResult result;
		do {
			result = await socket.ReceiveAsync( buffer.AsMemory(), cancellationToken );
			Assert.That( result.MessageType, Is.EqualTo( WebSocketMessageType.Text ) );
			await message.WriteAsync( buffer.AsMemory( 0, result.Count ), cancellationToken );
		} while( !result.EndOfMessage );

		foreach( string frame in Encoding.UTF8.GetString( message.ToArray() ).Split( '\u001e', StringSplitOptions.RemoveEmptyEntries ) ) {
			using JsonDocument document = JsonDocument.Parse( frame );
			pending.Enqueue( document.RootElement.Clone() );
		}
		return pending.Dequeue();
	}
}
