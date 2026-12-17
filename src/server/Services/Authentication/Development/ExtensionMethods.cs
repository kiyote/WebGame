using System.IO.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace WebGame.Server.Services.Authentication.Development;

internal static class ExtensionMethods {
	internal const string HubAuthorizationPolicy = "Hub";

	public static IServiceCollection AddDevelopmentAuthentication(
		this IServiceCollection services,
		DevelopmentAuthenticationOptions options
	) {
		services.TryAddSingleton<IFileSystem, FileSystem>();
		_ = services
			.AddSingleton( options )
			.AddSingleton<IDevelopmentAuthenticationService, DevelopmentAuthenticationService>()
			.AddSessionAuthentication(
				CookieAuthenticationDefaults.AuthenticationScheme,
				CookieAuthenticationDefaults.AuthenticationScheme
			)
			.AddCookie(
				options => {
					ConfigureSessionCookie( options );
					options.LoginPath = "/login";
					options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
					options.ExpireTimeSpan = TimeSpan.FromHours( 1 );
				}
			);
		return services;
	}

	private static AuthenticationBuilder AddSessionAuthentication(
		this IServiceCollection services,
		string sessionScheme,
		string challengeScheme
	) {
		_ = services
			.AddAuthorizationBuilder()
			.AddPolicy(
				HubAuthorizationPolicy,
				policy => policy.AddAuthenticationSchemes( sessionScheme ).RequireAuthenticatedUser()
			);
		return services.AddAuthentication(
			options => {
				options.DefaultScheme = sessionScheme;
				options.DefaultChallengeScheme = challengeScheme;
			}
		);
	}

	private static void ConfigureSessionCookie(
		CookieAuthenticationOptions options
	) {
		options.Cookie.Name = "WebGame.Auth";
		options.Cookie.HttpOnly = true;
		options.Cookie.SameSite = SameSiteMode.Lax;
	}
}
