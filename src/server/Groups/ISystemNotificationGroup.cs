namespace WebGame.Server.Groups;

public interface ISystemNotificationGroup {

	Task JoinGroupAsync( string connectionId );

	Task LeaveGroupAsync( string connectionId );
}
