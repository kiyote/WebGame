namespace WebGame.Server.Services;

internal static class ExtensionMethods {

	public static IServiceCollection AddServices(
		this IServiceCollection services
	) {
		return services
			.AddSingleton<IAuthenticationService, DevelopmentAuthenticationService>();
	}
}
