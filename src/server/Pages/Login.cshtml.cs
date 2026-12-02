using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace WebGame.Server.Pages;

[ResponseCache( Location = ResponseCacheLocation.None, NoStore = true )]
internal sealed class LoginModel : PageModel {

	private readonly Services.IAuthenticationService _authentication;
	private readonly IWebHostEnvironment _environment;

	public LoginModel(
		Services.IAuthenticationService authentication,
		IWebHostEnvironment environment
	) {
		_authentication = authentication;
		_environment = environment;
	}

	[BindProperty]
	[Required( ErrorMessage = "Enter a username." )]
	[StringLength( 64, ErrorMessage = "Use a username of 64 characters or fewer." )]
	public string UserName { get; set; } = string.Empty;

	public bool IsDevelopment => _environment.IsDevelopment();

	public IActionResult OnGet() {
		return User.Identity?.IsAuthenticated == true
			? LocalRedirect( "/" )
			: Page();
	}

	public async Task<IActionResult> OnPostAsync() {
		if( !ModelState.IsValid ) {
			return Page();
		}

		ClaimsPrincipal? user = _authentication.Authenticate( UserName );
		if( user is null ) {
			ModelState.AddModelError( string.Empty, "Development sign-in is unavailable or the username is invalid." );
			return Page();
		}

		await HttpContext.SignInAsync( CookieAuthenticationDefaults.AuthenticationScheme, user );
		return LocalRedirect( "/" );
	}
}
