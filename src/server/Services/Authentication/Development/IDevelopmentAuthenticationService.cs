using System.Security.Claims;

namespace WebGame.Server.Services.Authentication.Development;

internal interface IDevelopmentAuthenticationService {
	ClaimsPrincipal? Authenticate( string userName, string password );

	ClaimsPrincipal? Register( string userName, string password );
}
