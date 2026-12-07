namespace WebGame.Server.Groups;

internal interface ISystemNotificationGroup {

	Task JoinGroupAsync( string connectionId, string userName );

	Task LeaveGroupAsync( string connectionId, string userName );

	Task BroadcastChatMessageAsync( string message, string userName );

	Task BroadcastChatMessageAsync( string message, ChatMessageSeverity severity = ChatMessageSeverity.Normal );
}
