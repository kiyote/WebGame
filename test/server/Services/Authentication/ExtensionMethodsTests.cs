using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using WebGame.Server.Hubs;

namespace WebGame.Server.Tests.Services.Authentication;

public sealed class ExtensionMethodsTests {
	[Test]
	public async Task DevelopmentAuthentication_CannotBeSelectedInProduction() {
		await using WebApplicationFactory<AppHub> factory = new WebApplicationFactory<AppHub>();
		await using WebApplicationFactory<AppHub> application = factory.WithWebHostBuilder( builder =>
			builder.UseEnvironment( "Production" ).UseSetting( "Authentication:Provider", "Development" ) );

		Assert.That( () => _ = application.Services, Throws.InvalidOperationException
			.With.Message.EqualTo( "Development authentication requires the Development environment." ) );
	}
}
