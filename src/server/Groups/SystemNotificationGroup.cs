using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Chat;

namespace WebGame.Server.Groups;

internal sealed class SystemNotificationGroup : ISystemNotificationGroup {
	private const string GroupName = "SystemNotification";
	private readonly IHubContext<AppHub> _hub;
	private readonly ILogger<SystemNotificationGroup> _logger;
	private readonly IChatMessageProcessor _chatMessageProcessor;

	public SystemNotificationGroup(
		IHubContext<AppHub> hub,
		ILogger<SystemNotificationGroup> logger,
		IChatMessageProcessor chatMessageProcessor
	) {
		_hub = hub;
		_logger = logger;
		_chatMessageProcessor = chatMessageProcessor;
	}

	public async Task JoinGroupAsync(
		string connectionId,
		string userName
	) {
		_logger.ClientJoined( connectionId, userName );
		await _hub.Groups.AddToGroupAsync( connectionId, GroupName );
		await _hub.Clients.GroupExcept( GroupName, [ connectionId ] ).SendAsync( "ClientConnected", $"{userName} connected" );
	}

	public async Task LeaveGroupAsync(
		string connectionId,
		string userName
	) {
		await _hub.Groups.RemoveFromGroupAsync( connectionId, GroupName );
		_logger.ClientLeft( connectionId, userName );
		await _hub.Clients.Group( GroupName ).SendAsync( "ClientDisconnected", $"{userName} disconnected" );
	}

	public Task BroadcastChatMessageAsync(
		string message,
		string userName
	) => BroadcastAsync( userName, _chatMessageProcessor.Process( message ), ChatMessageSeverity.Normal );

	public Task BroadcastChatMessageAsync(
		string message,
		ChatMessageSeverity severity = ChatMessageSeverity.Normal
	) => BroadcastAsync( null, message, severity );

	private Task BroadcastAsync( string? sender, string message, ChatMessageSeverity severity ) {
		string severityName = severity switch {
			ChatMessageSeverity.Normal => "normal",
			ChatMessageSeverity.Important => "important",
			_ => throw new ArgumentOutOfRangeException( nameof( severity ), severity, "Unsupported chat message severity." )
		};
		return _hub.Clients.Group( GroupName ).SendAsync( "ChatMessage", new ChatMessagePayload( sender, message, severityName ) );
	}

	private sealed record ChatMessagePayload( string? Sender, string Message, string Severity );
}
