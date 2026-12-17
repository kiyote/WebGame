using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WebGame.Server.Hubs;
using WebGame.Server.Scene.Chat;
using WebGame.Server.Services.Chat;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.HubTestClient;

namespace WebGame.Server.Tests.Scene;

public sealed class ChatManagerTests {
	[Test]
	public async Task ChatManager_PublishesEditsAndRemovalsAndProcessesOnlyPlayerMessages() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.Replace(
				ServiceDescriptor.Singleton<IChatMessageProcessor, TestChatMessageProcessor>() ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		(WebSocket? socket, string _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;
		_ = await StartSceneAsync( client, cancellationToken );

		IChatManager chat = application.Services.GetRequiredService<IChatManager>();
		Guid playerMessage = chat.Add( "Hello :)", "alice" );
		await AssertChatMessageAsync( client, "alice", "Processed: Hello :)", "normal", cancellationToken );
		Guid announcement = chat.Add( "Announcement :)", ChatMessageSeverity.Important );
		await AssertChatMessageAsync( client, null, "Announcement :)", "important", cancellationToken );

		chat.Update( playerMessage, "Edited :)" );
		JsonElement snapshot = await ReceiveSceneAsync( client, cancellationToken );
		JsonElement history = snapshot.EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "chat" ).GetProperty( "data" );
		Assert.Multiple( () => {
			Assert.That( history.GetArrayLength(), Is.EqualTo( 2 ) );
			Assert.That( history[ 0 ].GetProperty( "id" ).GetGuid(), Is.EqualTo( playerMessage ) );
			Assert.That( history[ 0 ].GetProperty( "sender" ).GetString(), Is.EqualTo( "alice" ) );
			Assert.That( history[ 0 ].GetProperty( "message" ).GetString(), Is.EqualTo( "Processed: Edited :)" ) );
			Assert.That( history[ 1 ].GetProperty( "id" ).GetGuid(), Is.EqualTo( announcement ) );
		} );
		chat.Remove( playerMessage );
		snapshot = await ReceiveSceneAsync( client, cancellationToken );
		history = snapshot.EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "chat" ).GetProperty( "data" );
		Assert.That( history.GetArrayLength(), Is.EqualTo( 1 ) );
		Assert.That( history[ 0 ].GetProperty( "id" ).GetGuid(), Is.EqualTo( announcement ) );
		chat.Update( announcement, "Revised announcement :)" );
		await AssertChatMessageAsync( client, null, "Revised announcement :)", "important", cancellationToken );
		chat.Remove( announcement );
		snapshot = await ReceiveSceneAsync( client, cancellationToken );
		Assert.That( snapshot.EnumerateArray().Select( item => item.GetProperty( "id" ).GetString() ),
			Does.Not.Contain( "chat" ) );
	}

	[Test]
	public async Task ChatManager_LateSubscriberReceivesOnlyLatest200Messages() {
		await using DevelopmentApplication application = new();
		using CancellationTokenSource timeout = new( TimeSpan.FromSeconds( 10 ) );
		CancellationToken token = timeout.Token;
		IChatManager chat = application.Services.GetRequiredService<IChatManager>();
		List<Guid> ids = [];
		for( int i = 0; i < 201; i++ ) {
			ids.Add( chat.Add( "Announcement" ) );
		}

		(WebSocket? socket, string _) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket client = socket;
		JsonElement snapshot = await StartSceneAsync( client, token );
		JsonElement history = snapshot.EnumerateArray().Single( item => item.GetProperty( "id" ).GetString() == "chat" ).GetProperty( "data" );
		Assert.That( history.EnumerateArray().Select( entry => entry.GetProperty( "id" ).GetGuid() ), Is.EqualTo( ids.Skip( 1 ) ) );
		_ = Assert.Throws<KeyNotFoundException>( () => chat.Update( ids[ 0 ], "Not retained" ) );
		_ = Assert.Throws<KeyNotFoundException>( () => chat.Remove( ids[ 0 ] ) );
	}

	private sealed class TestChatMessageProcessor : IChatMessageProcessor {
		public string Process( string message ) {
			return $"Processed: {message}";
		}
	}
}
