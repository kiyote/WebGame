using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WebGame.Server.Hubs;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;
using static WebGame.Server.Tests.TestSupport.CognitoApplication;

namespace WebGame.Server.Tests.Services.Authentication.Cognito;

public sealed class ExtensionMethodsTests {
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
			GetAuthenticationCookie( response ), WebGame.Server.Services.Authentication.Cognito.ExtensionMethods.CognitoSessionScheme );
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
}
