using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Groups.Payloads;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Chat;

namespace WebGame.Server.Groups;

internal static class ExtensionMethods {

	public static IServiceCollection AddGroups(
		this IServiceCollection services
	) {
		return services
			.AddEmojiChatProcessor()
			.AddSingleton<IPositionUpdatePublisher, PositionUpdatePublisher>()
			.AddSingleton<ISystemNotificationGroup, SystemNotificationGroup>();
	}

	public static IServiceCollection AddBatchedGroup(
		this IServiceCollection services,
		string groupName,
		TimeSpan? flushInterval = null,
		int maxBatchCount = 100
	) {
		ArgumentException.ThrowIfNullOrWhiteSpace( groupName );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( maxBatchCount );
		TimeSpan interval = flushInterval ?? TimeSpan.FromMilliseconds( 100 );
		if( interval.TotalMilliseconds is < 1 or > uint.MaxValue - 1 ) {
			throw new ArgumentOutOfRangeException( nameof( flushInterval ), flushInterval, "The interval is outside the supported timer range." );
		}
		if( services.Any( service => service.ServiceType == typeof( BatchedGroup ) && Equals( service.ServiceKey, groupName ) ) ) {
			throw new InvalidOperationException( $"Batching is already registered for group '{groupName}'." );
		}

		return services
			.AddKeyedSingleton( groupName, new BatchedGroup( groupName, maxBatchCount ) )
			.AddSingleton<IHostedService>( provider => new BatchedGroupSender(
				provider.GetRequiredKeyedService<BatchedGroup>( groupName ),
				provider.GetRequiredService<IHubContext<AppHub>>(),
				provider.GetRequiredService<TimeProvider>(),
				interval,
				maxBatchCount ) );
	}
}
