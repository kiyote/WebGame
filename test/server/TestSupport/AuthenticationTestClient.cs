using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests.TestSupport;

internal static class AuthenticationTestClient {
	internal const string TestPassword = "webgame-test-password";

	internal static HttpClient CreateBrowserClient(
		WebApplicationFactory<AppHub> application
	) {
		return application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false,
			BaseAddress = new Uri( "https://localhost" )
		} );
	}

	internal static async Task<Dictionary<string, string>> GetLoginFormAsync(
		HttpClient client,
		string userName,
		CancellationToken cancellationToken = default
	) {
		return new Dictionary<string, string> {
			[ "UserName" ] = userName,
			[ "Password" ] = TestPassword,
			[ "__RequestVerificationToken" ] = await GetAntiforgeryTokenAsync( client, "/login", cancellationToken )
		};
	}

	internal static async Task<string> GetAntiforgeryTokenAsync(
		HttpClient client,
		string path,
		CancellationToken cancellationToken = default
	) {
		using HttpResponseMessage response = await client.GetAsync( path, cancellationToken );
		response.EnsureSuccessStatusCode();
		string html = await response.Content.ReadAsStringAsync( cancellationToken );
		Match token = Regex.Match( html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""" );
		Assert.That( token.Success, Is.True, "The form must include an antiforgery token." );
		return WebUtility.HtmlDecode( token.Groups[ 1 ].Value );
	}
	internal static async Task<string> SignInAsync(
		HttpClient client,
		string userName = "test-user",
		CancellationToken cancellationToken = default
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

	internal static AuthenticationTicket ReadAuthenticationTicket(
		WebApplicationFactory<AppHub> application,
		string cookie,
		string scheme = CookieAuthenticationDefaults.AuthenticationScheme
	) {
		CookieAuthenticationOptions options = application.Services
			.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
			.Get( scheme );
		return options.TicketDataFormat.Unprotect( cookie[ "WebGame.Auth=".Length.. ] )
			?? throw new InvalidOperationException( "The authentication cookie could not be decrypted." );
	}
}
