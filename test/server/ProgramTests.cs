using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests;

public sealed class ProgramTests {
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

	[Test]
	public async Task Health_ReturnsHealthyStatus() {
		await using WebApplicationFactory<AppHub> application = new WebApplicationFactory<AppHub>();
		using HttpClient client = application.CreateClient();

		using HttpResponseMessage response = await client.GetAsync( "/api/health" );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement health = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.That( health.GetProperty( "status" ).GetString(), Is.EqualTo( "ok" ) );
	}
}
