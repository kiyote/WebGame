using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WebGame.Server.Services.Authentication.Development;

namespace WebGame.Server.Pages.Authentication.Development;

[ResponseCache( Location = ResponseCacheLocation.None, NoStore = true )]
[RequireHttps]
internal sealed class LoginModel : PageModel {

	private readonly IDevelopmentAuthenticationService _authentication;

	public LoginModel(
		IDevelopmentAuthenticationService authentication
	) {
		_authentication = authentication;
	}

	[BindProperty]
	[Required( ErrorMessage = "Enter a username." )]
	[StringLength( 64, ErrorMessage = "Use a username of 64 characters or fewer." )]
	public string UserName { get; set; } = string.Empty;

	[BindProperty]
	[Required( ErrorMessage = "Enter a password." )]
	[StringLength( 1024, ErrorMessage = "Use a password of 1024 characters or fewer." )]
	public string Password { get; set; } = string.Empty;

	public IActionResult OnGet() {
		return User.Identity?.IsAuthenticated == true
			? LocalRedirect( "/" )
			: Page();
	}

	public async Task<IActionResult> OnPostAsync() {
		if( !ModelState.IsValid ) {
			return Page();
		}

		ClaimsPrincipal? user = _authentication.Authenticate( UserName, Password );
		if( user is null ) {
			ModelState.AddModelError( string.Empty, "Invalid username or password." );
			return Page();
		}

		await HttpContext.SignInAsync( CookieAuthenticationDefaults.AuthenticationScheme, user );
		return LocalRedirect( "/" );
	}
}
