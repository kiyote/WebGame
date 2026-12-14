using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests.TestSupport;

internal static class CognitoApplication {
	internal const string CognitoAuthority = "https://cognito-idp.us-east-1.amazonaws.com/us-east-1_test";
	internal const string CognitoLoginOrigin = "https://webgame-test.auth.us-east-1.amazoncognito.com";
	internal const string CognitoClientId = "webgame-test";
	internal const string CognitoClientSecret = "fake-test-secret";

	internal static WebApplicationFactory<AppHub> CreateCognitoApplication(
		WebApplicationFactory<AppHub> factory,
		Action<OpenIdConnectOptions>? configure = null,
		string environment = "Production"
	) {
		return factory.WithWebHostBuilder( builder => {
			_ = builder.UseEnvironment( environment )
				.UseSetting( "Authentication:Provider", "Cognito" )
				.UseSetting( "Authentication:Cognito:Authority", CognitoAuthority )
				.UseSetting( "Authentication:Cognito:ClientId", CognitoClientId )
				.UseSetting( "Authentication:Cognito:ClientSecret", CognitoClientSecret )
				.ConfigureServices( services => services.Configure<OpenIdConnectOptions>(
					OpenIdConnectDefaults.AuthenticationScheme, options => {
						options.Configuration = new OpenIdConnectConfiguration {
							Issuer = CognitoAuthority,
							AuthorizationEndpoint = CognitoLoginOrigin + "/oauth2/authorize",
							TokenEndpoint = CognitoLoginOrigin + "/oauth2/token"
						};
						configure?.Invoke( options );
					} ) );
		} );
	}
}
