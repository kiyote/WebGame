using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace WebGame.Server.Services;

internal sealed class DevelopmentAuthenticationService : IAuthenticationService {

	private readonly IWebHostEnvironment _environment;

	public DevelopmentAuthenticationService(
		IWebHostEnvironment environment
	) {
		_environment = environment;
	}

	public ClaimsPrincipal? Authenticate(
		string userName
	) {
		if( !_environment.IsDevelopment()
			|| string.IsNullOrWhiteSpace( userName )
			|| userName.Length > 64
		) {
			return null;
		}

		string name = userName.Trim();
		string userId = Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( name ) ) );
		ClaimsIdentity identity = new ClaimsIdentity(
			[
				new Claim( ClaimTypes.NameIdentifier, userId ),
				new Claim( ClaimTypes.Name, name )
			],
			CookieAuthenticationDefaults.AuthenticationScheme );
		return new ClaimsPrincipal( identity );
	}
}
