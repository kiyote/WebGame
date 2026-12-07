using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Groups;

namespace WebGame.Server.Hubs;

internal sealed class AppHub : Hub {

	private readonly ILogger<AppHub> _logger;
	private readonly ISystemNotificationGroup _systemNotifications;

	public AppHub(
		ILogger<AppHub> logger,
		ISystemNotificationGroup systemNotifications
	) {
		_logger = logger;
		_systemNotifications = systemNotifications;
	}

	public bool Ping() => !Context.ConnectionAborted.IsCancellationRequested;

	public Task SendChatMessage( string message ) {
		if( string.IsNullOrWhiteSpace( message ) || message.Length > 500 ) {
			throw new HubException( "Chat messages must contain non-whitespace text and be at most 500 characters." );
		}

		return _systemNotifications.BroadcastChatMessageAsync( message, GetUserName() );
	}

	public override async Task OnConnectedAsync() {
		string userName = GetUserName();
		_logger.ClientConnected( Context.ConnectionId, userName );
		await _systemNotifications.JoinGroupAsync( Context.ConnectionId, userName );
		await base.OnConnectedAsync();
	}

	public override async Task OnDisconnectedAsync( Exception? exception ) {
		string userName = GetUserName();
		_logger.ClientDisconnected( Context.ConnectionId, userName );
		await _systemNotifications.LeaveGroupAsync( Context.ConnectionId, userName );
		await base.OnDisconnectedAsync( exception );
	}

	private string GetUserName() {
		string? userName = Context.User?.Identity?.Name ?? Context.UserIdentifier;
		if( string.IsNullOrWhiteSpace( userName ) ) {
			throw new InvalidOperationException( "An authenticated hub connection must include a name or user ID." );
		}
		return userName;
	}
}
