using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Groups;

namespace WebGame.Server.Hubs;

public sealed class AppHub : Hub {

	private readonly ILogger<AppHub> _logger;
	private readonly ISystemNotificationGroup _systemNotifications;

	public AppHub(
		ILogger<AppHub> logger,
		ISystemNotificationGroup systemNotifications
	) {
		_logger = logger;
		_systemNotifications = systemNotifications;
	}

	public override async Task OnConnectedAsync() {
		_logger.ClientConnected( Context.ConnectionId );
		await _systemNotifications.JoinGroupAsync( Context.ConnectionId );
		await base.OnConnectedAsync();
	}

	public override async Task OnDisconnectedAsync( Exception? exception ) {
		_logger.ClientDisconnected( Context.ConnectionId );
		await _systemNotifications.LeaveGroupAsync( Context.ConnectionId );
		await base.OnDisconnectedAsync( exception );
	}
}
