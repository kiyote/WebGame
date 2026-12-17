using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests.TestSupport;

internal static partial class AuthenticationTestClient {
	internal const string TestPassword = "webgame-test-password";

	internal static HttpClient CreateBrowserClient(
		WebApplicationFactory<AppHub> application
	) {
		return application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false,
			BaseAddress = new Uri( "https://localhost" )
		} );
	}

	internal static Task<Dictionary<string, string>> GetLoginFormAsync( HttpClient client, string userName ) {
		return GetLoginFormAsync( client, userName, CancellationToken.None );
	}

	internal static async Task<Dictionary<string, string>> GetLoginFormAsync(
		HttpClient client,
		string userName,
		CancellationToken cancellationToken
	) {
		return new Dictionary<string, string> {
			[ "UserName" ] = userName,
			[ "Password" ] = TestPassword,
			[ "__RequestVerificationToken" ] = await GetAntiforgeryTokenAsync( client, "/login", cancellationToken )
		};
	}

	internal static Task<string> GetAntiforgeryTokenAsync( HttpClient client, string path ) {
		return GetAntiforgeryTokenAsync( client, path, CancellationToken.None );
	}

	internal static async Task<string> GetAntiforgeryTokenAsync(
		HttpClient client,
		string path,
		CancellationToken cancellationToken
	) {
		using HttpResponseMessage response = await client.GetAsync( path, cancellationToken );
		_ = response.EnsureSuccessStatusCode();
		string html = await response.Content.ReadAsStringAsync( cancellationToken );
		Match token = MyRegex.Match( html );
		Assert.That( token.Success, Is.True, "The form must include an antiforgery token." );
		return WebUtility.HtmlDecode( token.Groups[ 1 ].Value );
	}
	internal static Task<string> SignInAsync( HttpClient client ) {
		return SignInAsync( client, "test-user", CancellationToken.None );
	}

	internal static Task<string> SignInAsync( HttpClient client, string userName ) {
		return SignInAsync( client, userName, CancellationToken.None );
	}

	internal static Task<string> SignInAsync( HttpClient client, CancellationToken cancellationToken ) {
		return SignInAsync( client, "test-user", cancellationToken );
	}

	internal static async Task<string> SignInAsync(
		HttpClient client,
		string userName,
		CancellationToken cancellationToken
	) {
		Dictionary<string, string> form = await GetLoginFormAsync( client, userName, cancellationToken );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );
		using HttpResponseMessage response = await client.PostAsync(
			"/login", content, cancellationToken );
		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
		return GetAuthenticationCookie( response );
	}

	internal static string GetAuthenticationCookie(
		HttpResponseMessage response
	) {
		return response.Headers.GetValues( "Set-Cookie" )
			.Single( value => value.StartsWith( "WebGame.Auth=", StringComparison.Ordinal ) )
			.Split( ';' )[ 0 ];
	}

	internal static AuthenticationTicket ReadAuthenticationTicket( WebApplicationFactory<AppHub> application, string cookie ) {
		return ReadAuthenticationTicket( application, cookie, CookieAuthenticationDefaults.AuthenticationScheme );
	}

	internal static AuthenticationTicket ReadAuthenticationTicket(
		WebApplicationFactory<AppHub> application,
		string cookie,
		string scheme
	) {
		CookieAuthenticationOptions options = application.Services
			.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
			.Get( scheme );
		return options.TicketDataFormat.Unprotect( cookie[ "WebGame.Auth=".Length.. ] )
			?? throw new InvalidOperationException( "The authentication cookie could not be decrypted." );
	}

	[GeneratedRegex( """name="__RequestVerificationToken"[^>]*value="([^"]+)""" )]
	private static partial Regex MyRegex { get; }
}
