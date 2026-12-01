using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WebGame.Server.Tests;

public sealed class ServerEndpointTests {
	[Test]
	public async Task Health_ReturnsHealthyStatus() {
		await using WebApplicationFactory<Program> application = new WebApplicationFactory<Program>();
		using HttpClient client = application.CreateClient();

		using HttpResponseMessage response = await client.GetAsync( "/api/health" );

		Assert.That( response.StatusCode, Is.EqualTo( HttpStatusCode.OK ) );

		JsonElement health = await response.Content.ReadFromJsonAsync<JsonElement>();

		Assert.That( health.GetProperty( "status" ).GetString(), Is.EqualTo( "ok" ) );
	}

	[Test]
	public async Task GameHub_NegotiatesAConnectionWithWebSocketSupport() {
		await using WebApplicationFactory<Program> application = new WebApplicationFactory<Program>();
		using HttpClient client = application.CreateClient();

		using HttpResponseMessage response = await client.PostAsync( "/hubs/game/negotiate?negotiateVersion=1", content: null );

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
}
