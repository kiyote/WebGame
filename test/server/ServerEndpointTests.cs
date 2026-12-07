using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Authentication.Development;
using WebGame.Server.Services.Chat;

namespace WebGame.Server.Tests;

public sealed class ServerEndpointTests {
	private static readonly ConditionalWeakTable<WebSocket, Queue<JsonElement>> _pendingHubMessages = new();
	private const string CognitoAuthority = "https://cognito-idp.us-east-1.amazonaws.com/us-east-1_test";
	private const string CognitoLoginOrigin = "https://webgame-test.auth.us-east-1.amazoncognito.com";
	private const string CognitoClientId = "webgame-test";
	private const string CognitoClientSecret = "fake-test-secret";
	private const string TestPassword = "webgame-test-password";

	[TestCase( "/" )]
	[TestCase( "/index.html" )]
	[TestCase( "/INDEX.HTML" )]
	public async Task MainPage_RedirectsUnauthenticatedUsersToLogin(
		string path
	) {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );

		using HttpResponseMessage response = await client.GetAsync( path );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( response.Headers.Location?.AbsolutePath, Is.EqualTo( "/login" ) );
			Assert.That( response.Headers.CacheControl?.NoStore, Is.True );
		} );
	}

	[TestCase( "/" )]
	[TestCase( "/index.html" )]
	[TestCase( "/INDEX.HTML" )]
	public async Task MainPage_CognitoRedirectsToManagedLoginWithPkce(
		string path
	) {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = CreateCognitoApplication( factory );
		using HttpClient client = CreateBrowserClient( application );

		using HttpResponseMessage response = await client.GetAsync( path );
		Uri location = response.Headers.Location ?? throw new InvalidOperationException( "No login redirect." );
		Dictionary<string, StringValues> query = QueryHelpers.ParseQuery( location.Query );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( location.GetLeftPart( UriPartial.Path ), Is.EqualTo( CognitoLoginOrigin + "/oauth2/authorize" ) );
			Assert.That( query[ "client_id" ].ToString(), Is.EqualTo( CognitoClientId ) );
			Assert.That( query[ "redirect_uri" ].ToString(), Is.EqualTo( "https://localhost/signin-oidc" ) );
			Assert.That( query[ "response_type" ].ToString(), Is.EqualTo( "code" ) );
			Assert.That( query[ "scope" ].ToString(), Is.EqualTo( "openid" ) );
			Assert.That( query[ "code_challenge_method" ].ToString(), Is.EqualTo( "S256" ) );
			Assert.That( query[ "code_challenge" ].ToString(), Is.Not.Empty );
		} );
	}

	[TestCase( "Player One", "Player One" )]
	[TestCase( null, null )]
	[TestCase( " ", null )]
	public async Task Cognito_CallbackIssuesClaimsOnlySession(
		string? preferredUsername,
		string? expectedName
	) {
		using RSA rsa = RSA.Create( 2048 );
		RsaSecurityKey key = new RsaSecurityKey( rsa ) { KeyId = "test-key" };
		using CognitoTokenEndpoint tokenEndpoint = new CognitoTokenEndpoint();
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = CreateCognitoApplication( factory,
			options => {
				options.Configuration!.SigningKeys.Add( key );
				options.BackchannelHttpHandler = tokenEndpoint;
			} );
		using HttpClient client = CreateBrowserClient( application );
		using HttpResponseMessage challenge = await client.GetAsync( "/index.html" );
		Uri location = challenge.Headers.Location ?? throw new InvalidOperationException( "No login redirect." );
		Dictionary<string, StringValues> query = QueryHelpers.ParseQuery( location.Query );
		DateTime expires = DateTime.UtcNow.AddMinutes( 15 );
		Dictionary<string, object> claims = new Dictionary<string, object> {
			[ "sub" ] = "cognito-player-id",
			[ "nonce" ] = query[ "nonce" ].ToString(),
			[ "email" ] = "player@example.test",
			[ "cognito:username" ] = "private-username"
		};
		if( preferredUsername is not null ) {
			claims.Add( "preferred_username", preferredUsername );
		}
		tokenEndpoint.IdToken = new JsonWebTokenHandler().CreateToken( new SecurityTokenDescriptor {
			Issuer = CognitoAuthority,
			Audience = CognitoClientId,
			Expires = expires,
			SigningCredentials = new SigningCredentials( key, SecurityAlgorithms.RsaSha256 ),
			Claims = claims
		} );
		string callback = QueryHelpers.AddQueryString( "/signin-oidc", new Dictionary<string, string?> {
			[ "code" ] = "test-code",
			[ "state" ] = query[ "state" ].ToString()
		} );

		using HttpResponseMessage response = await client.GetAsync( callback );
		AuthenticationTicket ticket = ReadAuthenticationTicket( application,
			GetAuthenticationCookie( response ), Services.Authentication.Cognito.ExtensionMethods.CognitoSessionScheme );
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( response.Headers.Location?.OriginalString, Is.EqualTo( "/index.html" ) );
			Assert.That( response.Headers.GetValues( "Set-Cookie" )
				.Single( value => value.StartsWith( "WebGame.Auth=", StringComparison.Ordinal ) ),
				Does.Contain( "secure" ).And.Contain( "httponly" ) );
			Assert.That( ticket.Principal.FindFirst( ClaimTypes.NameIdentifier )?.Value, Is.EqualTo( "cognito-player-id" ) );
			Assert.That( ticket.Principal.Identity?.Name, Is.EqualTo( expectedName ) );
			Assert.That( ticket.Principal.Claims.Select( claim => claim.Type ), Is.EquivalentTo(
				expectedName is null ? [ ClaimTypes.NameIdentifier ] : new[] { ClaimTypes.NameIdentifier, ClaimTypes.Name } ) );
			Assert.That( ticket.Properties.GetTokens(), Is.Empty );
			Assert.That( ticket.Properties.ExpiresUtc, Is.EqualTo( new DateTimeOffset( expires ) )
				.Within( TimeSpan.FromSeconds( 1 ) ) );
			Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		} );
	}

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

	[Test]
	public async Task Login_DevelopmentCookieUsesOneHourSlidingExpiration() {
		TestTimeProvider time = new TestTimeProvider();
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureServices( services =>
				services.PostConfigure<CookieAuthenticationOptions>(
					CookieAuthenticationDefaults.AuthenticationScheme,
					options => options.TimeProvider = time ) ) );
		using HttpClient client = CreateBrowserClient( application );
		string cookie = await SignInAsync( client );
		AuthenticationTicket initial = ReadAuthenticationTicket( application, cookie );
		Assert.That( initial.Properties.ExpiresUtc - initial.Properties.IssuedUtc, Is.EqualTo( TimeSpan.FromHours( 1 ) ) );

		time.UtcNow += TimeSpan.FromMinutes( 29 );
		using HttpResponseMessage beforeHalfway = await client.GetAsync( "/api/health" );
		Assert.That( beforeHalfway.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		Assert.That( beforeHalfway.Headers.Contains( "Set-Cookie" ), Is.False );

		time.UtcNow += TimeSpan.FromMinutes( 2 );
		using HttpResponseMessage afterHalfway = await client.GetAsync( "/api/health" );
		Assert.That( afterHalfway.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		AuthenticationTicket renewed = ReadAuthenticationTicket( application, GetAuthenticationCookie( afterHalfway ) );
		Assert.Multiple( () => {
			Assert.That( renewed.Properties.IssuedUtc, Is.EqualTo( time.UtcNow ) );
			Assert.That( renewed.Properties.ExpiresUtc, Is.EqualTo( time.UtcNow + TimeSpan.FromHours( 1 ) ) );
		} );

		time.UtcNow += TimeSpan.FromHours( 1 ) + TimeSpan.FromSeconds( 1 );
		using HttpResponseMessage expired = await client.PostAsync( "/hubs/app/negotiate", content: null );
		Assert.That( expired.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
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

	[Test]
	public async Task SignUp_PersistsCredentialsAndSignsInImmediately() {
		using SignUpCredentials credentials = new SignUpCredentials( useMissingDirectory: true );
		Assert.That( Directory.Exists( Path.GetDirectoryName( credentials.Path ) ), Is.False );
		await using DevelopmentApplication application = new DevelopmentApplication( credentials.Path );
		using HttpClient client = CreateBrowserClient( application );
		using HttpResponseMessage response = await SignUpAsync( client, "new-player", TestPassword, TestPassword );
		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
		Assert.That( response.Headers.Location?.OriginalString, Is.EqualTo( "/" ) );
		AuthenticationTicket ticket = ReadAuthenticationTicket( application, GetAuthenticationCookie( response ) );
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );

		string json = await File.ReadAllTextAsync( credentials.Path );
		using JsonDocument stored = JsonDocument.Parse( json );
		JsonElement entry = stored.RootElement.EnumerateArray().Single();
		Assert.Multiple( () => {
			Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
			Assert.That( ticket.Principal.Identity?.Name, Is.EqualTo( "new-player" ) );
			Assert.That( ticket.Principal.FindFirst( ClaimTypes.NameIdentifier )?.Value,
				Is.EqualTo( entry.GetProperty( "UserId" ).GetString() ).And.Not.Empty );
			Assert.That( entry.GetProperty( "PasswordHash" ).GetString(), Does.StartWith( "$argon2id$v=19$" ) );
			Assert.That( json, Does.Not.Contain( TestPassword ) );
		} );

		await using DevelopmentApplication restarted = new DevelopmentApplication( credentials.Path );
		using HttpClient newSession = CreateBrowserClient( restarted );
		_ = await SignInAsync( newSession, "new-player" );
	}

	[TestCase( "new-player", "different-password", "The passwords do not match." )]
	[TestCase( " PLAYER ", TestPassword, "That username is already in use." )]
	public async Task SignUp_RejectsInvalidRequestsWithoutChangingCredentials(
		string username,
		string confirmation,
		string error
	) {
		using SignUpCredentials credentials = new SignUpCredentials();
		File.Copy( Path.Combine( AppContext.BaseDirectory, "testing-credentials.json" ), credentials.Path );
		string original = await File.ReadAllTextAsync( credentials.Path );
		await using DevelopmentApplication application = new DevelopmentApplication( credentials.Path );
		using HttpClient client = CreateBrowserClient( application );

		using HttpResponseMessage response = await SignUpAsync( client, username, TestPassword, confirmation );
		string html = await response.Content.ReadAsStringAsync();
		string current = await File.ReadAllTextAsync( credentials.Path );
		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
			Assert.That( response.Headers.Contains( "Set-Cookie" ), Is.False );
			Assert.That( html, Does.Contain( error ).And.Not.Contain( TestPassword ).And.Not.Contain( confirmation ) );
			Assert.That( current, Is.EqualTo( original ) );
		} );
	}

	[TestCase( "Development", "/login" )]
	[TestCase( "Production", "/login" )]
	[TestCase( "Development", "/signup" )]
	[TestCase( "Production", "/signup" )]
	public async Task Cognito_DoesNotExposeTheDevelopmentAuthPages(
		string environment,
		string path
	) {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = CreateCognitoApplication(
			factory, environment: environment );
		using HttpClient client = CreateBrowserClient( application );
		using FormUrlEncodedContent content = new FormUrlEncodedContent(
			new Dictionary<string, string> { [ "UserName" ] = "player" } );
		using HttpResponseMessage page = await client.GetAsync( path );
		using HttpResponseMessage response = await client.PostAsync( path, content );
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );

		Assert.Multiple( () => {
			Assert.That( page.StatusCode, Is.EqualTo( HttpStatusCode.NotFound ) );
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.NotFound ) );
			Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
			Assert.That( negotiation.Headers.Location, Is.Null );
		} );
	}

	[Test]
	public async Task DevelopmentAuthentication_CannotBeSelectedInProduction() {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder( builder =>
			builder.UseEnvironment( "Production" ).UseSetting( "Authentication:Provider", "Development" ) );

		Assert.That( () => _ = application.Services, Throws.InvalidOperationException
			.With.Message.EqualTo( "Development authentication requires the Development environment." ) );
	}

	[Test]
	public async Task Login_DevelopmentCookiesAreRejectedOutsideDevelopment() {
		await using DevelopmentApplication development = new DevelopmentApplication();
		using HttpClient developmentClient = CreateBrowserClient( development );
		string cookie = await SignInAsync( developmentClient );
		await using WebApplicationFactory<AppHub> productionFactory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> production = CreateCognitoApplication( productionFactory );
		using HttpClient productionClient = CreateBrowserClient( production );
		productionClient.DefaultRequestHeaders.Add( "Cookie", cookie );

		using HttpResponseMessage response = await productionClient.PostAsync(
			"/hubs/app/negotiate?negotiateVersion=1", content: null );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
	}

	[Test]
	public async Task AppHub_RejectsUnauthenticatedNegotiation() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );

		using HttpResponseMessage response = await client.PostAsync( "/hubs/app/negotiate", content: null );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
	}

	[Test]
	public async Task Health_ReturnsHealthyStatus() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient();

		using HttpResponseMessage response = await client.GetAsync( "/api/health" );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement health = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.That( health.GetProperty( "status" ).GetString(), Is.EqualTo( "ok" ) );
	}

	[Test]
	public async Task AppHub_NegotiatesAConnectionWithWebSocketSupport() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using HttpClient client = CreateBrowserClient( application );
		_ = await SignInAsync( client );

		using HttpResponseMessage response = await client.PostAsync( "/hubs/app/negotiate?negotiateVersion=1", content: null );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement negotiation = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.Multiple( () => {
			Assert.That( negotiation.GetProperty( "connectionToken" ).GetString(), Is.Not.Null.And.Not.Empty );
			Assert.That(
				negotiation.GetProperty( "availableTransports" ).EnumerateArray()
					.Select( transport => transport.GetProperty( "transport" ).GetString() ),
				Does.Contain( "WebSockets" ) );
		} );
	}

	[Test]
	public async Task AppHub_LogsConnectionsAndDisconnectionsAndNotifiesOnlyOtherGroupMembers() {
		using ConnectionLogProvider logs = new ConnectionLogProvider();
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureLogging( logging => logging.AddProvider( logs ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, firstId) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		await AssertNoClientNotificationAsync( first, cancellationToken );

		var (secondSocket, secondId) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "bob connected", cancellationToken );

		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "charlie connected", cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", "charlie connected", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );

		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( secondId, "SystemNotification", cancellationToken );

		var (fourthSocket, fourthId) = await ConnectAppHubAsync( application, "dana", cancellationToken );
		using WebSocket fourth = fourthSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "dana connected", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientConnected", "dana connected", cancellationToken );
		await AssertNoClientNotificationAsync( fourth, cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		await fourth.CloseAsync( WebSocketCloseStatus.NormalClosure, "Test disconnect", cancellationToken );
		await AssertClientNotificationAsync( first, "ClientDisconnected", "dana disconnected", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientDisconnected", "dana disconnected", cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		foreach( var (connectionId, userName) in new[] {
			(firstId, "alice"), (secondId, "bob"), (thirdId, "charlie"), (fourthId, "dana")
		} ) {
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( AppHub ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} connected as {userName}." ), Is.EqualTo( 1 ) );
			Assert.That( logs.Entries.Count( entry =>
				entry.Category == typeof( SystemNotificationGroup ).FullName &&
				entry.Level == LogLevel.Information &&
				entry.Message == $"Client {connectionId} joined SystemNotifications as {userName}." ), Is.EqualTo( 1 ) );
		}
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( AppHub ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {fourthId} disconnected as dana." ), Is.EqualTo( 1 ) );
		Assert.That( logs.Entries.Count( entry =>
			entry.Category == typeof( SystemNotificationGroup ).FullName &&
			entry.Level == LogLevel.Information &&
			entry.Message == $"Client {fourthId} left SystemNotifications as dana." ), Is.EqualTo( 1 ) );
	}

	[Test]
	public async Task AppHub_BroadcastsUserAndServerChatOnlyToGroupMembers() {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		var (secondSocket, _) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "bob connected", cancellationToken );
		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", "charlie connected", cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", "charlie connected", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );
		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( thirdId, "SystemNotification", cancellationToken );

		const string emoticons = ":-)  :D\t;) :( :-p :O :/ :| :-| :'( <3";
		const string emojis = "\U0001F642  \U0001F603\t\U0001F609 \U0001F641 \U0001F61B \U0001F62E \U0001F615 \U0001F610 \U0001F610 \U0001F622 \u2764\uFE0F";
		string prefix = "Hello https://example.test/:)".PadRight( 499 - emoticons.Length, '!' ) + " ";
		string message = prefix + emoticons;
		string argument = JsonSerializer.Serialize( message );
		await SendHubMessageAsync( first,
			$$"""{"type":1,"invocationId":"chat","target":"SendChatMessage","arguments":[{{argument}}]}""",
			cancellationToken );
		await AssertChatMessageAsync( first, "alice", prefix + emojis, "normal", cancellationToken );
		await AssertChatMessageAsync( second, "alice", prefix + emojis, "normal", cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( first, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( completion.TryGetProperty( "error", out _ ), Is.False );
		} );

		ISystemNotificationGroup notifications = application.Services.GetRequiredService<ISystemNotificationGroup>();
		await notifications.BroadcastChatMessageAsync( "Server announcement :)" );
		await AssertChatMessageAsync( first, null, "Server announcement :)", "normal", cancellationToken );
		await AssertChatMessageAsync( second, null, "Server announcement :)", "normal", cancellationToken );
		await notifications.BroadcastChatMessageAsync( "Important announcement", ChatMessageSeverity.Important );
		await AssertChatMessageAsync( first, null, "Important announcement", "important", cancellationToken );
		await AssertChatMessageAsync( second, null, "Important announcement", "important", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );
	}

	[Test]
	public async Task SystemNotificationGroup_UsesInjectedProcessorOnlyForUserChat() {
		await using DevelopmentApplication factory = new DevelopmentApplication();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder(
			builder => builder.ConfigureServices( services => services.Replace(
				ServiceDescriptor.Singleton<IChatMessageProcessor, TestChatMessageProcessor>() ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		var (socket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;
		await AssertNoClientNotificationAsync( client, cancellationToken );

		ISystemNotificationGroup notifications = application.Services.GetRequiredService<ISystemNotificationGroup>();
		await notifications.BroadcastChatMessageAsync( "Hello :)", "alice" );
		await AssertChatMessageAsync( client, "alice", "Processed: Hello :)", "normal", cancellationToken );
		await notifications.BroadcastChatMessageAsync( "Announcement :)" );
		await AssertChatMessageAsync( client, null, "Announcement :)", "normal", cancellationToken );
	}

	[TestCase( 1, ' ' )]
	[TestCase( 501, 'a' )]
	public async Task AppHub_RejectsInvalidChatWithoutBroadcasting( int length, char character ) {
		await using DevelopmentApplication application = new DevelopmentApplication();
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;
		var (socket, _) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket client = socket;

		string message = JsonSerializer.Serialize( new string( character, length ) );
		await SendHubMessageAsync( client,
			$$"""{"type":1,"invocationId":"chat","target":"SendChatMessage","arguments":[{{message}}]}""",
			cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( client, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "chat" ) );
			Assert.That( completion.GetProperty( "error" ).GetString(), Does.Contain( "Chat messages must" ) );
		} );
		await AssertNoClientNotificationAsync( client, cancellationToken );
	}

	private static async Task<(WebSocket Socket, string ConnectionId)> ConnectAppHubAsync(
		WebApplicationFactory<AppHub> application,
		string userName,
		CancellationToken cancellationToken
	) {
		using HttpClient client = CreateBrowserClient( application );
		string cookie = await SignInAsync( client, userName, cancellationToken );
		using HttpResponseMessage response = await client.PostAsync(
			"/hubs/app/negotiate?negotiateVersion=1", content: null, cancellationToken );
		response.EnsureSuccessStatusCode();
		JsonElement negotiation = await response.Content.ReadFromJsonAsync<JsonElement>( cancellationToken );
		string connectionId = negotiation.GetProperty( "connectionId" ).GetString()!;
		string connectionToken = negotiation.GetProperty( "connectionToken" ).GetString()!;

		var webSocketClient = application.Server.CreateWebSocketClient();
		webSocketClient.ConfigureRequest = request => request.Headers.Cookie = cookie;
		WebSocket socket = await webSocketClient.ConnectAsync(
			new Uri( $"wss://localhost/hubs/app?id={Uri.EscapeDataString( connectionToken )}" ), cancellationToken );
		try {
			await SendHubMessageAsync( socket, """{"protocol":"json","version":1}""", cancellationToken );
			JsonElement handshake = await ReceiveHubMessageAsync( socket, cancellationToken );
			Assert.That( handshake.EnumerateObject().Count(), Is.Zero );
			return (socket, connectionId);
		} catch {
			socket.Dispose();
			throw;
		}
	}

	private static WebApplicationFactory<AppHub> CreateCognitoApplication(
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

	private static HttpClient CreateBrowserClient(
		WebApplicationFactory<AppHub> application
	) {
		return application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false,
			BaseAddress = new Uri( "https://localhost" )
		} );
	}

	private static async Task<Dictionary<string, string>> GetLoginFormAsync(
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

	private static async Task<string> GetAntiforgeryTokenAsync(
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

	private static async Task<HttpResponseMessage> SignUpAsync(
		HttpClient client,
		string userName,
		string password,
		string confirmation
	) {
		using FormUrlEncodedContent content = new FormUrlEncodedContent( new Dictionary<string, string> {
			[ "UserName" ] = userName,
			[ "Password" ] = password,
			[ "ConfirmPassword" ] = confirmation,
			[ "__RequestVerificationToken" ] = await GetAntiforgeryTokenAsync( client, "/signup" )
		} );
		return await client.PostAsync( "/signup", content );
	}

	private static async Task<string> SignInAsync(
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

	private static string GetAuthenticationCookie(
		HttpResponseMessage response
	) {
		return response.Headers.GetValues( "Set-Cookie" )
			.Single( value => value.StartsWith( "WebGame.Auth=", StringComparison.Ordinal ) )
			.Split( ';' )[ 0 ];
	}

	private static AuthenticationTicket ReadAuthenticationTicket(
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

	private static async Task AssertClientNotificationAsync(
		WebSocket socket,
		string eventName,
		string message,
		CancellationToken cancellationToken
	) {
		JsonElement notification = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( notification.GetProperty( "type" ).GetInt32(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "target" ).GetString(), Is.EqualTo( eventName ) );
			Assert.That( notification.GetProperty( "arguments" ).GetArrayLength(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "arguments" )[ 0 ].GetString(), Is.EqualTo( message ) );
		} );
	}

	private static async Task AssertChatMessageAsync(
		WebSocket socket,
		string? sender,
		string message,
		string severity,
		CancellationToken cancellationToken
	) {
		JsonElement notification = await ReceiveHubMessageAsync( socket, cancellationToken );
		JsonElement arguments = notification.GetProperty( "arguments" );
		Assert.That( arguments.GetArrayLength(), Is.EqualTo( 1 ) );
		JsonElement payload = arguments[ 0 ];
		Assert.Multiple( () => {
			Assert.That( notification.GetProperty( "type" ).GetInt32(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "target" ).GetString(), Is.EqualTo( "ChatMessage" ) );
			Assert.That( payload.GetProperty( "sender" ).GetString(), Is.EqualTo( sender ) );
			Assert.That( payload.GetProperty( "message" ).GetString(), Is.EqualTo( message ) );
			Assert.That( payload.GetProperty( "severity" ).GetString(), Is.EqualTo( severity ) );
		} );
	}

	private static async Task AssertNoClientNotificationAsync(
		WebSocket socket,
		CancellationToken cancellationToken
	) {
		// A completion acts as a barrier after OnConnectedAsync, avoiding a timeout-based absence check.
		await SendHubMessageAsync( socket,
			"""{"type":1,"invocationId":"probe","target":"NonexistentMethod","arguments":[]}""", cancellationToken );
		JsonElement completion = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( completion.GetProperty( "type" ).GetInt32(), Is.EqualTo( 3 ) );
			Assert.That( completion.GetProperty( "invocationId" ).GetString(), Is.EqualTo( "probe" ) );
		} );
	}

	private static async Task SendHubMessageAsync(
		WebSocket socket,
		string message,
		CancellationToken cancellationToken
	) {
		await socket.SendAsync( Encoding.UTF8.GetBytes( message + '\u001e' ).AsMemory(),
			WebSocketMessageType.Text, endOfMessage: true, cancellationToken );
	}

	private static async Task<JsonElement> ReceiveHubMessageAsync(
		WebSocket socket,
		CancellationToken cancellationToken
	) {
		Queue<JsonElement> pending = _pendingHubMessages.GetOrCreateValue( socket );
		if( pending.TryDequeue( out JsonElement next ) ) {
			return next;
		}

		using MemoryStream message = new MemoryStream();
		byte[] buffer = new byte[ 4096 ];
		ValueWebSocketReceiveResult result;
		do {
			result = await socket.ReceiveAsync( buffer.AsMemory(), cancellationToken );
			Assert.That( result.MessageType, Is.EqualTo( WebSocketMessageType.Text ) );
			await message.WriteAsync( buffer.AsMemory( 0, result.Count ), cancellationToken );
		} while( !result.EndOfMessage );

		foreach( string frame in Encoding.UTF8.GetString( message.ToArray() ).Split( '\u001e', StringSplitOptions.RemoveEmptyEntries ) ) {
			using JsonDocument document = JsonDocument.Parse( frame );
			pending.Enqueue( document.RootElement.Clone() );
		}
		return pending.Dequeue();
	}

	private sealed class TestChatMessageProcessor : IChatMessageProcessor {
		public string Process( string message ) => $"Processed: {message}";
	}

	private sealed class TestTimeProvider : TimeProvider {
		public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset( 2026, 1, 1, 0, 0, 0, TimeSpan.Zero );

		public override DateTimeOffset GetUtcNow() => UtcNow;
	}

	private sealed class DevelopmentApplication : WebApplicationFactory<AppHub> {
		private readonly string _credentialsPath;

		public DevelopmentApplication( string? credentialsPath = null ) {
			_credentialsPath = credentialsPath ?? Path.Combine( AppContext.BaseDirectory, "testing-credentials.json" );
		}

		protected override void ConfigureWebHost( IWebHostBuilder builder ) {
			_ = builder.UseSetting( $"{WebGame.Server.Services.Authentication.AuthenticationOptions.Section}:{DevelopmentAuthenticationOptions.Section}:{nameof( DevelopmentAuthenticationOptions.CredentialsFile )}",
				_credentialsPath );
		}
	}

	private sealed class SignUpCredentials : IDisposable {
		private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory( "webgame-signup-" );
		private readonly string _credentialsDirectory;

		public SignUpCredentials( bool useMissingDirectory = false ) {
			_credentialsDirectory = useMissingDirectory
				? System.IO.Path.Combine( _directory.FullName, "authentication" )
				: _directory.FullName;
		}

		public string Path => System.IO.Path.Combine( _credentialsDirectory, "credentials.json" );

		public void Dispose() {
			if( Directory.Exists( _credentialsDirectory ) ) {
				File.Delete( Path );
				if( _credentialsDirectory != _directory.FullName ) {
					Directory.Delete( _credentialsDirectory );
				}
			}
			_directory.Delete();
		}
	}

	private sealed class CognitoTokenEndpoint : HttpMessageHandler {
		public string? IdToken { get; set; }

		protected override async Task<HttpResponseMessage> SendAsync(
			HttpRequestMessage request,
			CancellationToken cancellationToken
		) {
			if( request.Method != HttpMethod.Post || request.RequestUri?.AbsoluteUri != CognitoLoginOrigin + "/oauth2/token" ) {
				throw new InvalidOperationException( "Unexpected Cognito backchannel request." );
			}

			string form = await request.Content!.ReadAsStringAsync( cancellationToken );
			Dictionary<string, StringValues> fields = QueryHelpers.ParseQuery( form );
			if( fields[ "client_id" ].ToString() != CognitoClientId ||
				fields[ "client_secret" ].ToString() != CognitoClientSecret ) {
				throw new InvalidOperationException( "The token exchange did not use the configured test client credentials." );
			}

			return new HttpResponseMessage( HttpStatusCode.OK ) {
				Content = JsonContent.Create( new {
					access_token = "test-access-token",
					id_token = IdToken ?? throw new InvalidOperationException( "No test ID token was configured." ),
					refresh_token = "test-refresh-token",
					token_type = "Bearer"
				} )
			};
		}
	}

	private sealed class ConnectionLogProvider : ILoggerProvider {
		public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

		public ILogger CreateLogger( string categoryName ) => new ConnectionLogger( categoryName, Entries );

		public void Dispose() {
		}

		private sealed class ConnectionLogger : ILogger {
			private readonly string _category;
			private readonly ConcurrentQueue<(string Category, LogLevel Level, string Message)> _entries;

			public ConnectionLogger(
				string category,
				ConcurrentQueue<(string Category, LogLevel Level, string Message)> entries
			) {
				_category = category;
				_entries = entries;
			}

			public IDisposable? BeginScope<TState>( TState state ) where TState : notnull => null;

			public bool IsEnabled( LogLevel logLevel ) => true;

			public void Log<TState>(
				LogLevel logLevel,
				EventId eventId,
				TState state,
				Exception? exception,
				Func<TState, Exception?, string> formatter
			) {
				_entries.Enqueue( (_category, logLevel, formatter( state, exception )) );
			}
		}
	}
}
