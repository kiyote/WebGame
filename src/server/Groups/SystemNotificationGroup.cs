using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Hubs;

namespace WebGame.Server.Groups;

public sealed class SystemNotificationGroup : ISystemNotificationGroup {
	private const string GroupName = "SystemNotification";
	private readonly IHubContext<AppHub> _hub;
	private readonly ILogger<SystemNotificationGroup> _logger;

	public SystemNotificationGroup(
		IHubContext<AppHub> hub,
		ILogger<SystemNotificationGroup> logger
	) {
		_hub = hub;
		_logger = logger;
	}

	public async Task JoinGroupAsync(
		string connectionId
	) {
		_logger.ClientJoined( connectionId );
		await _hub.Groups.AddToGroupAsync( connectionId, GroupName );
		await _hub.Clients.GroupExcept( GroupName, [ connectionId ] ).SendAsync( "ClientConnected", connectionId );
	}

	public async Task LeaveGroupAsync(
		string connectionId
	) {
		await _hub.Groups.RemoveFromGroupAsync( connectionId, GroupName );
		_logger.ClientLeft( connectionId );
		await _hub.Clients.Group( GroupName ).SendAsync( "ClientDisconnected", connectionId );
	}

}
