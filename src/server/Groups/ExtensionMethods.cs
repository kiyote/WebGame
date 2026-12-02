namespace WebGame.Server.Groups;

internal static class ExtensionMethods {

	public static IServiceCollection AddGroups(
		this IServiceCollection services
	) {
		return services
			.AddSingleton<ISystemNotificationGroup, SystemNotificationGroup>();
	}
}
