using System.Security.Claims;

namespace WebGame.Server.Services;

internal interface IAuthenticationService {

	ClaimsPrincipal? Authenticate( string userName );

}
