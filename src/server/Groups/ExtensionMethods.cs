namespace WebGame.Server.Groups;

public static class ExtensionMethods {

	public static IServiceCollection AddGroups(
		this IServiceCollection services
	) {
		return services
			.AddSingleton<ISystemNotificationGroup, SystemNotificationGroup>();
	}
}
