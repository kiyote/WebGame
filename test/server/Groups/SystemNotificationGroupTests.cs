using System.Net.WebSockets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Chat;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.HubTestClient;

namespace WebGame.Server.Tests.Groups;

public sealed class SystemNotificationGroupTests {
	[Test]
	public async Task SystemNotificationGroup_UsesInjectedProcessorOnlyForUserChat() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.Replace(
				ServiceDescriptor.Singleton<IChatMessageProcessor, TestChatMessageProcessor>() ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		var (socket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;
		await AssertNoClientNotificationAsync( client, cancellationToken );

		ISystemNotificationGroup notifications = application.Services.GetRequiredService<ISystemNotificationGroup>();
		await notifications.BroadcastChatMessageAsync( "Hello :)", "alice" );
		await AssertChatMessageAsync( client, "alice", "Processed: Hello :)", "normal", cancellationToken );
		await notifications.BroadcastChatMessageAsync( "Announcement :)" );
		await AssertChatMessageAsync( client, null, "Announcement :)", "normal", cancellationToken );
	}

	private sealed class TestChatMessageProcessor : IChatMessageProcessor {
		public string Process( string message ) => $"Processed: {message}";
	}
}
