using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WebGame.Server.Hubs;
using WebGame.Server.Tests.TestSupport;
using static WebGame.Server.Tests.TestSupport.AuthenticationTestClient;
using static WebGame.Server.Tests.TestSupport.CognitoApplication;

namespace WebGame.Server.Tests.Services.Authentication.Development;

public sealed class ExtensionMethodsTests {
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

	private sealed class TestTimeProvider : TimeProvider {
		public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset( 2026, 1, 1, 0, 0, 0, TimeSpan.Zero );

		public override DateTimeOffset GetUtcNow() {
			return UtcNow;
		}
	}
}
