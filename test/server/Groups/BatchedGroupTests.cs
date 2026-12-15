using System.Net.WebSockets;
using System.Numerics;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using WebGame.Server.Groups;
using WebGame.Server.Groups.Payloads;
using WebGame.Server.Hubs;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.HubTestClient;

namespace WebGame.Server.Tests.Groups;

public sealed class BatchedGroupTests {
	private const string GroupName = "TestBatch";

	[Test]
	public async Task DefaultCutoff_SendsOneBatchWithMixedPayloadsInOrderBeforeTimer() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.AddBatchedGroup(
				GroupName, flushInterval: TimeSpan.FromMinutes( 1 ) ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken token = timeout.Token;
		var (socket, connectionId) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket client = socket;
		BatchedGroup group = await JoinBatchGroupAsync( application, connectionId, token );

		IPositionUpdatePublisher positions = application.Services.GetRequiredService<IPositionUpdatePublisher>();
		await positions.EnqueueAsync( group, 42, 0.5f, new Vector2( 1, 2 ), new Vector2( -3, 4 ), token );
		for( int i = 1; i < 99; i++ ) {
			await group.EnqueueAsync( "Update", i, token );
		}
		await AssertNoClientNotificationAsync( client, token );
		await group.EnqueueAsync( "Notice", "Ready", token );

		JsonElement items = await ReceiveBatchAsync( client, token );
		JsonElement update = items[0].GetProperty( "payload" );
		Assert.Multiple( () => {
			Assert.That( items.GetArrayLength(), Is.EqualTo( 100 ) );
			Assert.That( items[0].GetProperty( "type" ).GetString(), Is.EqualTo( "PositionUpdate" ) );
			Assert.That( update.GetProperty( "objectId" ).GetInt32(), Is.EqualTo( 42 ) );
			Assert.That( update.GetProperty( "heading" ).GetSingle(), Is.EqualTo( 0.5f ) );
			Assert.That( update.GetProperty( "position" ).GetProperty( "x" ).GetSingle(), Is.EqualTo( 1f ) );
			Assert.That( update.GetProperty( "position" ).GetProperty( "y" ).GetSingle(), Is.EqualTo( 2f ) );
			Assert.That( update.GetProperty( "velocity" ).GetProperty( "x" ).GetSingle(), Is.EqualTo( -3f ) );
			Assert.That( update.GetProperty( "velocity" ).GetProperty( "y" ).GetSingle(), Is.EqualTo( 4f ) );
			Assert.That( items[98].GetProperty( "payload" ).GetInt32(), Is.EqualTo( 98 ) );
			Assert.That( items[99].GetProperty( "type" ).GetString(), Is.EqualTo( "Notice" ) );
			Assert.That( items[99].GetProperty( "payload" ).GetString(), Is.EqualTo( "Ready" ) );
		} );
	}

	[Test]
	public async Task Timer_FlushesPartialBatch() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.AddBatchedGroup( GroupName ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken token = timeout.Token;
		var (socket, connectionId) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket client = socket;
		BatchedGroup group = await JoinBatchGroupAsync( application, connectionId, token );

		await group.EnqueueAsync( "Notice", "Ready", token );

		JsonElement items = await ReceiveBatchAsync( client, token );
		Assert.That( items.GetArrayLength(), Is.EqualTo( 1 ) );
		Assert.That( items[0].GetProperty( "payload" ).GetString(), Is.EqualTo( "Ready" ) );
	}

	[Test]
	public async Task FullReceivingBuffer_WaitsForSwapWithoutChangingInFlightBatch() {
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		BatchedGroup group = new BatchedGroup( GroupName, maxBatchCount: 1 );
		await group.EnqueueAsync( "Notice", "first", timeout.Token );
		List<BatchedGroupItem> inFlight = group.Swap( [] );
		await group.EnqueueAsync( "Notice", "second", timeout.Token );
		Task waiting = group.EnqueueAsync( "Notice", "third", timeout.Token ).AsTask();

		Assert.That( waiting.IsCompleted, Is.False );
		Assert.That( inFlight.Single().Payload, Is.EqualTo( "first" ) );
		inFlight.Clear();
		List<BatchedGroupItem> next = group.Swap( inFlight );
		await waiting;

		Assert.That( next.Single().Payload, Is.EqualTo( "second" ) );
		next.Clear();
		Assert.That( group.Swap( next ).Single().Payload, Is.EqualTo( "third" ) );
	}

	private static async Task<BatchedGroup> JoinBatchGroupAsync(
		WebApplicationFactory<AppHub> application, string connectionId, CancellationToken token
	) {
		await application.Services.GetRequiredService<IHubContext<AppHub>>().Groups.AddToGroupAsync( connectionId, GroupName, token );
		return application.Services.GetRequiredKeyedService<BatchedGroup>( GroupName );
	}

	private static async Task<JsonElement> ReceiveBatchAsync( WebSocket client, CancellationToken token ) {
		JsonElement message = await ReceiveHubMessageAsync( client, token );
		Assert.That( message.GetProperty( "target" ).GetString(), Is.EqualTo( "GroupBatch" ) );
		JsonElement arguments = message.GetProperty( "arguments" );
		Assert.That( arguments.GetArrayLength(), Is.EqualTo( 1 ) );
		return arguments[0].GetProperty( "items" );
	}
}
