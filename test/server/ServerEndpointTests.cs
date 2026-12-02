using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests;

public sealed class ServerEndpointTests {
	[TestCase( "/", "Development" )]
	[TestCase( "/index.html", "Development" )]
	[TestCase( "/INDEX.HTML", "Development" )]
	[TestCase( "/", "Production" )]
	[TestCase( "/index.html", "Production" )]
	[TestCase( "/INDEX.HTML", "Production" )]
	public async Task MainPage_RedirectsUnauthenticatedUsersToLogin(
		string path,
		string environment
	) {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.UseEnvironment( environment ) );
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );

		using HttpResponseMessage response = await client.GetAsync( path );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( response.Headers.Location?.AbsolutePath, Is.EqualTo( "/login" ) );
			Assert.That( response.Headers.CacheControl?.NoStore ?? false,
				Is.EqualTo( environment == "Development" ) );
		} );
	}

	[TestCase( "Development" )]
	[TestCase( "Production" )]
	public async Task Login_ResponsesAreNeverCached(
		string environment
	) {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.UseEnvironment( environment ) );
		using HttpClient client = application.CreateClient();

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
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
		Dictionary<string, string> form = await GetLoginFormAsync( client, "player" );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync(
			"/login?ReturnUrl=https://example.com", content );

		Assert.Multiple( () => {
			Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
			Assert.That( response.Headers.Location?.OriginalString, Is.EqualTo( "/" ) );
			Assert.That( response.Headers.GetValues( "Set-Cookie" )
				.Single( value => value.StartsWith( "WebGame.Auth=", StringComparison.Ordinal ) ),
				Does.Contain( "httponly" ).And.Contain( "samesite=lax" ) );
		} );

		using HttpResponseMessage loginPage = await client.GetAsync( "/login" );
		Assert.That( loginPage.StatusCode, Is.EqualTo( HttpStatusCode.Redirect ) );
		Assert.That( loginPage.Headers.Location?.OriginalString, Is.EqualTo( "/" ) );
	}

	[TestCase( "alice", "2BD806C97F0E00AF1A1FC3328FA763A9269723C8DB8FAC4F93AF71DB186D6E90" )]
	[TestCase( " alice ", "2BD806C97F0E00AF1A1FC3328FA763A9269723C8DB8FAC4F93AF71DB186D6E90" )]
	[TestCase( "bob", "81B637D8FCD2C6DA6359E6963113A1170DE795E4B725B84D1E0B4CFD9EC58CE9" )]
	public async Task Login_StoresHashedUserIdInCookie(
		string userName,
		string expectedUserId
	) {
		ArgumentNullException.ThrowIfNull( userName );
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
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
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureServices( services =>
				services.PostConfigure<CookieAuthenticationOptions>(
					CookieAuthenticationDefaults.AuthenticationScheme,
					options => options.TimeProvider = time ) ) );
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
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
		using HttpClient client = application.CreateClient();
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
	public async Task Login_RejectsPostsWithoutAnAntiforgeryToken() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient();
		using FormUrlEncodedContent content = new FormUrlEncodedContent(
			new Dictionary<string, string> { [ "UserName" ] = "player" } );

		using HttpResponseMessage response = await client.PostAsync( "/login", content );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.BadRequest ) );
	}

	[Test]
	public async Task Login_DoesNotAuthenticateOutsideDevelopment() {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.UseEnvironment( "Production" ) );
		using HttpClient client = application.CreateClient();
		Dictionary<string, string> form = await GetLoginFormAsync( client, "player" );
		using FormUrlEncodedContent content = new FormUrlEncodedContent( form );

		using HttpResponseMessage response = await client.PostAsync( "/login", content );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );
		Assert.That( await response.Content.ReadAsStringAsync(),
			Does.Contain( "Development sign-in is unavailable" ) );
		using HttpResponseMessage negotiation = await client.PostAsync( "/hubs/app/negotiate", content: null );
		Assert.That( negotiation.StatusCode, Is.EqualTo( HttpStatusCode.Unauthorized ) );
	}

	[Test]
	public async Task Login_DevelopmentCookiesAreRejectedOutsideDevelopment() {
		await using WebApplicationFactory<AppHub> development = new WebApplicationFactory<AppHub>();
		using HttpClient developmentClient = development.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
		string cookie = await SignInAsync( developmentClient );
		await using WebApplicationFactory<AppHub> productionFactory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> production = productionFactory
			.WithWebHostBuilder( builder => builder.UseEnvironment( "Production" ) );
		using HttpClient productionClient = production.CreateClient();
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
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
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
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory
			.WithWebHostBuilder( builder => builder.ConfigureLogging( logging => logging.AddProvider( logs ) ) );
		using CancellationTokenSource timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
		CancellationToken cancellationToken = timeout.Token;

		var (firstSocket, firstId) = await ConnectAppHubAsync( application, "alice", cancellationToken );
		using WebSocket first = firstSocket;
		await AssertNoClientNotificationAsync( first, cancellationToken );

		var (secondSocket, secondId) = await ConnectAppHubAsync( application, "bob", cancellationToken );
		using WebSocket second = secondSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", secondId, "bob", cancellationToken );

		var (thirdSocket, thirdId) = await ConnectAppHubAsync( application, "charlie", cancellationToken );
		using WebSocket third = thirdSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", thirdId, "charlie", cancellationToken );
		await AssertClientNotificationAsync( second, "ClientConnected", thirdId, "charlie", cancellationToken );
		await AssertNoClientNotificationAsync( third, cancellationToken );

		IHubContext<AppHub> hub = application.Services.GetRequiredService<IHubContext<AppHub>>();
		await hub.Groups.RemoveFromGroupAsync( secondId, "SystemNotification", cancellationToken );

		var (fourthSocket, fourthId) = await ConnectAppHubAsync( application, "dana", cancellationToken );
		using WebSocket fourth = fourthSocket;
		await AssertClientNotificationAsync( first, "ClientConnected", fourthId, "dana", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientConnected", fourthId, "dana", cancellationToken );
		await AssertNoClientNotificationAsync( fourth, cancellationToken );
		await AssertNoClientNotificationAsync( second, cancellationToken );

		await fourth.CloseAsync( WebSocketCloseStatus.NormalClosure, "Test disconnect", cancellationToken );
		await AssertClientNotificationAsync( first, "ClientDisconnected", fourthId, "dana", cancellationToken );
		await AssertClientNotificationAsync( third, "ClientDisconnected", fourthId, "dana", cancellationToken );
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

	private static async Task<(WebSocket Socket, string ConnectionId)> ConnectAppHubAsync(
		WebApplicationFactory<AppHub> application,
		string userName,
		CancellationToken cancellationToken
	) {
		using HttpClient client = application.CreateClient( new WebApplicationFactoryClientOptions {
			AllowAutoRedirect = false
		} );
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
			new Uri( $"ws://localhost/hubs/app?id={Uri.EscapeDataString( connectionToken )}" ), cancellationToken );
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

	private static async Task<Dictionary<string, string>> GetLoginFormAsync(
		HttpClient client,
		string userName,
		CancellationToken cancellationToken = default
	) {
		using HttpResponseMessage response = await client.GetAsync( "/login", cancellationToken );
		response.EnsureSuccessStatusCode();
		string html = await response.Content.ReadAsStringAsync( cancellationToken );
		Match token = Regex.Match( html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""" );
		Assert.That( token.Success, Is.True, "The login form must include an antiforgery token." );
		return new Dictionary<string, string> {
			[ "UserName" ] = userName,
			[ "__RequestVerificationToken" ] = WebUtility.HtmlDecode( token.Groups[ 1 ].Value )
		};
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
		string cookie
	) {
		CookieAuthenticationOptions options = application.Services
			.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
			.Get( CookieAuthenticationDefaults.AuthenticationScheme );
		return options.TicketDataFormat.Unprotect( cookie[ "WebGame.Auth=".Length.. ] )
			?? throw new InvalidOperationException( "The authentication cookie could not be decrypted." );
	}

	private static async Task AssertClientNotificationAsync(
		WebSocket socket,
		string eventName,
		string connectionId,
		string userName,
		CancellationToken cancellationToken
	) {
		JsonElement notification = await ReceiveHubMessageAsync( socket, cancellationToken );
		Assert.Multiple( () => {
			Assert.That( notification.GetProperty( "type" ).GetInt32(), Is.EqualTo( 1 ) );
			Assert.That( notification.GetProperty( "target" ).GetString(), Is.EqualTo( eventName ) );
			Assert.That( notification.GetProperty( "arguments" ).GetArrayLength(), Is.EqualTo( 2 ) );
			Assert.That( notification.GetProperty( "arguments" )[ 0 ].GetString(), Is.EqualTo( connectionId ) );
			Assert.That( notification.GetProperty( "arguments" )[ 1 ].GetString(), Is.EqualTo( userName ) );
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
		using MemoryStream message = new MemoryStream();
		byte[] buffer = new byte[ 4096 ];
		ValueWebSocketReceiveResult result;
		do {
			result = await socket.ReceiveAsync( buffer.AsMemory(), cancellationToken );
			Assert.That( result.MessageType, Is.EqualTo( WebSocketMessageType.Text ) );
			await message.WriteAsync( buffer.AsMemory( 0, result.Count ), cancellationToken );
		} while( !result.EndOfMessage );

		using JsonDocument document = JsonDocument.Parse(
			Encoding.UTF8.GetString( message.ToArray() ).TrimEnd( '\u001e' ) );
		return document.RootElement.Clone();
	}

	private sealed class TestTimeProvider : TimeProvider {
		public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset( 2026, 1, 1, 0, 0, 0, TimeSpan.Zero );

		public override DateTimeOffset GetUtcNow() => UtcNow;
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
