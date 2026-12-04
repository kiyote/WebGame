using WebGame.Server.Services.Authentication.Cognito;
using WebGame.Server.Services.Authentication.Development;

namespace WebGame.Server.Services.Authentication;

internal static class ExtensionMethods {

	public static IServiceCollection AddAuthentication(
		this IServiceCollection services,
		IConfiguration configuration,
		IWebHostEnvironment environment
	) {
		IConfigurationSection authenticationSection = configuration.GetSection( AuthenticationOptions.Section );
		AuthenticationOptions authenticationOptions = authenticationSection.Get<AuthenticationOptions>()
			?? throw new InvalidOperationException( "Missing Authentication configuration." );

		switch( authenticationOptions.Provider ) {
			case DevelopmentAuthenticationOptions.Section:
				if( !environment.IsDevelopment() ) {
					throw new InvalidOperationException( "Development authentication requires the Development environment." );
				}
				IConfigurationSection developmentAuthenticationSection = authenticationSection.GetSection( DevelopmentAuthenticationOptions.Section );
				DevelopmentAuthenticationOptions developmentAuthenticationOptions = developmentAuthenticationSection.Get<DevelopmentAuthenticationOptions>()
					?? throw new InvalidOperationException( "Missing Development Authentication configuration." );
				_ = services.AddDevelopmentAuthentication( developmentAuthenticationOptions );
				break;
			case CognitoAuthenticationOptions.Section:
				IConfigurationSection cognitoAuthenticationSection = authenticationSection.GetSection( CognitoAuthenticationOptions.Section );
				CognitoAuthenticationOptions cognitoAuthenticationOptions = cognitoAuthenticationSection.Get<CognitoAuthenticationOptions>()
					?? throw new InvalidOperationException( "Missing Cognito Authentication configuration." );
				_ = services.AddCognitoAuthentication( cognitoAuthenticationOptions );
				break;
			default:
				throw new InvalidOperationException( "Authentication:Provider must be set to a valid value." );
		}

		return services;
	}
}
