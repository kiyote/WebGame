using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;

namespace WebGame.Server.Tests.Pages.Authentication.Development;

public sealed class SignUpModelTests {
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

	private sealed class SignUpCredentials : IDisposable {
		private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory( "webgame-signup-" );
		private readonly string _credentialsDirectory;

		public SignUpCredentials() : this( useMissingDirectory: false ) {
		}

		public SignUpCredentials( bool useMissingDirectory ) {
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
}
