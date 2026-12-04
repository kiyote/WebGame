using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace WebGame.Server.Services.Authentication.Cognito;

internal static class ExtensionMethods {
	internal const string HubAuthorizationPolicy = "Hub";
	// A separate scheme prevents Cognito mode from accepting development cookies.
	internal const string CognitoSessionScheme = "CognitoSession";

	public static IServiceCollection AddCognitoAuthentication(
		this IServiceCollection services,
		CognitoAuthenticationOptions cognito
	) {
		if( !Uri.TryCreate( cognito.Authority, UriKind.Absolute, out Uri? issuer )
			|| issuer.Scheme != Uri.UriSchemeHttps
		) {
			throw new InvalidOperationException( $"'Authority' must be an HTTPS issuer URL." );
		}
		if( string.IsNullOrWhiteSpace( cognito.ClientId ) || string.IsNullOrWhiteSpace( cognito.ClientSecret ) ) {
			throw new InvalidOperationException( "Cognito requires Authentication:Cognito:ClientId and Authentication:Cognito:ClientSecret." );
		}

		_ = services.Configure<RazorPagesOptions>(
				options => {
					options.Conventions.AddPageRouteModelConvention( "/Login", model => model.Selectors.Clear() );
					options.Conventions.AddPageRouteModelConvention( "/SignUp", model => model.Selectors.Clear() );
				}
			)
			.AddSessionAuthentication(
				CognitoSessionScheme,
				OpenIdConnectDefaults.AuthenticationScheme
			)
			.AddCookie(
				CognitoSessionScheme,
				options => {
					ConfigureSessionCookie( options );
					options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
					options.SlidingExpiration = false;
					options.Events.OnRedirectToLogin = context => {
						context.Response.StatusCode = StatusCodes.Status401Unauthorized;
						return Task.CompletedTask;
					};
				}
			)
			.AddOpenIdConnect(
				options => {
					options.SignInScheme = CognitoSessionScheme;
					options.Authority = cognito.Authority;
					options.ClientId = cognito.ClientId;
					options.ClientSecret = cognito.ClientSecret;
					options.ResponseType = OpenIdConnectResponseType.Code;
					options.ResponseMode = OpenIdConnectResponseMode.Query;
					options.UsePkce = true;
					options.UseTokenLifetime = true;
					options.MapInboundClaims = false;
					options.SaveTokens = false;
					options.Scope.Clear();
					options.Scope.Add( "openid" );
					options.Events.OnTicketReceived = KeepApplicationClaimsAsync;
				}
			);
		return services;

	}

	private static Task KeepApplicationClaimsAsync(
		TicketReceivedContext context
	) {
		string? subject = context.Principal?.FindFirst( "sub" )?.Value;
		if( string.IsNullOrWhiteSpace( subject ) ) {
			throw new InvalidOperationException( "The Cognito identity is missing its subject claim." );
		}

		ClaimsIdentity identity = new ClaimsIdentity(
			[ new Claim( ClaimTypes.NameIdentifier, subject ) ],
			context.Scheme.Name
		);
		string? preferredUsername = context.Principal?.FindFirst( "preferred_username" )?.Value;
		if( !string.IsNullOrWhiteSpace( preferredUsername ) ) {
			identity.AddClaim( new Claim( ClaimTypes.Name, preferredUsername ) );
		}

		context.Principal = new ClaimsPrincipal( identity );
		return Task.CompletedTask;
	}

	private static string GetRequiredSetting(
		IConfigurationSection configuration,
		string key
	) {
		string? value = configuration[ key ];
		return !string.IsNullOrWhiteSpace( value )
			? value
			: throw new InvalidOperationException( $"Missing required setting '{configuration.Path}:{key}'." );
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
