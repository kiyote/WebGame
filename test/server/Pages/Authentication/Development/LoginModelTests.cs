using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using WebGame.Server.Hubs;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;

namespace WebGame.Server.Tests.Pages.Authentication.Development;

public sealed class LoginModelTests {
	[Test]
	public async Task Login_ResponsesAreNeverCached() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );

		using HttpResponseMessage page = await client.GetAsync( "/login" );
		Assert.That( page.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		Assert.That( page.Headers.CacheControl?.NoStore, Is.True );

		Dictionary<string, string> form = await GetLoginFormAsync( client, " " );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );
		using HttpResponseMessage error = await client.PostAsync( "/login", content );
		Assert.That( error.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		Assert.That( error.Headers.CacheControl?.NoStore, Is.True );
	}

	[Test]
	public async Task Login_IssuesAnHttpOnlyCookieAndAlwaysReturnsToMainPage() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		Dictionary<string, string> form = await GetLoginFormAsync( client, "player" );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync(
			"/login?ReturnUrl=https://example.com", content );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( response.Headers.Location?.OriginalString, Is.EqualTo( "/" ) );
			Assert.That( response.Headers.GetValues( "Set-Cookie" )
				.Single( value => value.StartsWith( "WebGame.Auth=", StringComparison.Ordinal ) ),
				Does.Contain( "httponly" ).And.Contain( "secure" ).And.Contain( "samesite=lax" ) );
		} );

		using HttpResponseMessage loginPage = await client.GetAsync( "/login" );
		Assert.That( loginPage.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
		Assert.That( loginPage.Headers.Location?.OriginalString, Is.EqualTo( "/" ) );
	}

	[TestCase( "alice", "fixture-alice" )]
	[TestCase( " alice ", "fixture-alice" )]
	[TestCase( "bob", "fixture-bob" )]
	public async Task Login_StoresConfiguredUserIdInCookie(
		string userName,
		string expectedUserId
	) {
		ArgumentNullException.ThrowIfNull( userName );
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		string cookie = await SignInAsync( client, userName );
		AuthenticationTicket ticket = ReadAuthenticationTicket( application, cookie );

		Assert.Multiple( () => {
			Assert.That( ticket.Principal.FindFirst( ClaimTypes.NameIdentifier )?.Value, Is.EqualTo( expectedUserId ) );
			Assert.That( ticket.Principal.Identity?.Name, Is.EqualTo( userName.Trim() ) );
		} );
	}

	[TestCase( "" )]
	[TestCase( "   " )]
	[TestCase( "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" )]
	public async Task Login_RejectsInvalidUsernames(
		string userName
	) {
		ArgumentNullException.ThrowIfNull( userName );
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = CreateBrowserClient( application );
		Dictionary<string, string> form = await GetLoginFormAsync( client, userName );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync( "/login", content );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		Assert.That( await response.Content.ReadAsStringAsync(), Does.Contain(
			userName.Length > 64 ? "Use a username of 64 characters or fewer." : "Enter a username." ) );
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );
		Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
	}

	[Test]
	public async Task Login_RejectsIncorrectPasswordsWithoutEchoingThem() {
		const string wrongPassword = "wrong-test-password";
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		Dictionary<string, string> form = await GetLoginFormAsync( client, "player" );
		form[ "Password" ] = wrongPassword;
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync( "/login", content );
		string html = await response.Content.ReadAsStringAsync();
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
			Assert.That( html, Does.Contain( "Invalid username or password." ).And.Not.Contain( wrongPassword ) );
			Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
		} );
	}

	[Test]
	public async Task Login_RejectsHttpPosts() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		Dictionary<string, string> form = await GetLoginFormAsync( client, "player" );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync( "http://localhost/login", content );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Forbidden ) );
	}

	[Test]
	public async Task Login_RejectsPostsWithoutAnAntiforgeryToken() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = CreateBrowserClient( application );
		using FormUrlEncodedContent content = new FormUrlEncodedContent(
			new Dictionary<string, string> { [ "UserName" ] = "player" } );

		using HttpResponseMessage response = await client.PostAsync( "/login", content );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.BadRequest ) );
	}
}
