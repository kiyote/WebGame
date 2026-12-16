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
	public async Task TimerFlushesFullBatchWithMixedPayloadsInOrder() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.AddBatchedGroup(
				GroupName, flushInterval: TimeSpan.FromMilliseconds( 100 ) ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken token = timeout.Token;
		var (socket, connectionId) = await ConnectAppHubAsync( application, "alice", token );
		using WebSocket client = socket;
		BatchedGroup group = await JoinBatchGroupAsync( application, connectionId, token );

		IPositionUpdatePublisher positions = application.Services.GetRequiredService<IPositionUpdatePublisher>();
		await positions.EnqueueAsync( group, 42, 1, 0.5f, new Vector2( 1, 2 ), new Vector2( -3, 4 ), token );
		for( int i = 1; i < 99; i++ ) {
			await group.EnqueueAsync( "Update", i, 1, new TestPayload( i, i ), token );
		}
		await group.EnqueueAsync( "Notice", 100, 1, new TestPayload( 100, "Ready" ), token );

		List<JsonElement> receivedItems = [];
		while( receivedItems.Count < 100 ) {
			JsonElement batch = await ReceiveBatchAsync( client, token );
			receivedItems.AddRange( batch.EnumerateArray().Select( item => item.Clone() ) );
		}
		JsonElement[] items = receivedItems.ToArray();
		JsonElement update = items[0].GetProperty( "payload" );
		Assert.Multiple( () => {
			Assert.That( items.Length, Is.EqualTo( 100 ) );
			Assert.That( items[0].GetProperty( "type" ).GetString(), Is.EqualTo( "PositionUpdate" ) );
			Assert.That( items[0].GetProperty( "tick" ).GetInt64(), Is.EqualTo( 1 ) );
			Assert.That( update.GetProperty( "objectId" ).GetInt32(), Is.EqualTo( 42 ) );
			Assert.That( update.GetProperty( "heading" ).GetSingle(), Is.EqualTo( 0.5f ) );
			Assert.That( update.GetProperty( "position" ).GetProperty( "x" ).GetSingle(), Is.EqualTo( 1f ) );
			Assert.That( update.GetProperty( "position" ).GetProperty( "y" ).GetSingle(), Is.EqualTo( 2f ) );
			Assert.That( update.GetProperty( "velocity" ).GetProperty( "x" ).GetSingle(), Is.EqualTo( -3f ) );
			Assert.That( update.GetProperty( "velocity" ).GetProperty( "y" ).GetSingle(), Is.EqualTo( 4f ) );
			Assert.That( items[98].GetProperty( "payload" ).GetProperty( "value" ).GetInt32(), Is.EqualTo( 98 ) );
			Assert.That( items[99].GetProperty( "type" ).GetString(), Is.EqualTo( "Notice" ) );
			Assert.That( items[99].GetProperty( "payload" ).GetProperty( "value" ).GetString(), Is.EqualTo( "Ready" ) );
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

		await group.EnqueueAsync( "Notice", 1, 1, new TestPayload( 1, "Ready" ), token );

		JsonElement items = await ReceiveBatchAsync( client, token );
		Assert.That( items.GetArrayLength(), Is.EqualTo( 1 ) );
		Assert.That( items[0].GetProperty( "payload" ).GetProperty( "value" ).GetString(), Is.EqualTo( "Ready" ) );
	}

	[Test]
	public async Task FullReceivingBuffer_WaitsForSwapWithoutChangingInFlightBatch() {
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		BatchedGroup group = new BatchedGroup( GroupName, maxBatchCount: 1 );
		await group.EnqueueAsync( "Notice", 1, 1, new TestPayload( 1, "first" ), timeout.Token );
		List<BatchedGroupItem> inFlight = group.Swap( [] );
		await group.EnqueueAsync( "Notice", 1, 2, new TestPayload( 1, "second" ), timeout.Token );
		await group.EnqueueAsync( "Notice", 1, 1, new TestPayload( 1, "stale" ), timeout.Token );
		Task waiting = group.EnqueueAsync( "Notice", 2, 1, new TestPayload( 2, "third" ), timeout.Token ).AsTask();

		Assert.That( waiting.IsCompleted, Is.False );
		Assert.That( GetValue( inFlight.Single() ), Is.EqualTo( "first" ) );
		group.CompleteSend();
		inFlight.Clear();
		List<BatchedGroupItem> next = group.Swap( inFlight );
		await waiting;

		Assert.That( GetValue( next.Single() ), Is.EqualTo( "second" ) );
		group.CompleteSend();
		next.Clear();
		List<BatchedGroupItem> third = group.Swap( next );
		Assert.That( GetValue( third.Single() ), Is.EqualTo( "third" ) );
		group.CompleteSend();
	}

	[Test]
	public async Task Enqueue_CoalescesNewestTickPerTypeAndObjectId() {
		BatchedGroup group = new BatchedGroup( GroupName, maxBatchCount: 4 );
		await group.EnqueueAsync( "Update", 1, 10, new TestPayload( 1, "new" ) );
		await group.EnqueueAsync( "Update", 1, 9, new TestPayload( 1, "stale" ) );
		await group.EnqueueAsync( "Update", 1, 10, new TestPayload( 1, "same tick replacement" ) );
		await group.EnqueueAsync( "OtherUpdate", 1, 8, new TestPayload( 1, "other type" ) );
		await group.EnqueueAsync( "Update", 2, 7, new TestPayload( 2, "other object" ) );

		List<BatchedGroupItem> batch = group.Swap( [] );

		Assert.Multiple( () => {
			Assert.That( batch.Count, Is.EqualTo( 3 ) );
			Assert.That( batch[0].Tick, Is.EqualTo( 10 ) );
			Assert.That( GetValue( batch[0] ), Is.EqualTo( "same tick replacement" ) );
			Assert.That( batch[1].Type, Is.EqualTo( "OtherUpdate" ) );
			Assert.That( batch[2].Tick, Is.EqualTo( 7 ) );
		} );
	}

	[Test]
	public async Task HighWaterCount_IncludesInFlightAndReceivingItems() {
		BatchedGroup group = new BatchedGroup( GroupName, maxBatchCount: 3 );
		await group.EnqueueAsync( "Update", 1, 1, new TestPayload( 1, "in flight" ) );
		List<BatchedGroupItem> inFlight = group.Swap( [] );
		await group.EnqueueAsync( "Update", 2, 1, new TestPayload( 2, "receiving" ) );

		Assert.That( group.ReadAndResetHighWaterCount(), Is.EqualTo( 2 ) );

		group.CompleteSend();
		inFlight.Clear();
	}

	private static object? GetValue( BatchedGroupItem item ) => ( (TestPayload)item.Payload! ).Value;

	private sealed record TestPayload( int ObjectId, object? Value );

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
