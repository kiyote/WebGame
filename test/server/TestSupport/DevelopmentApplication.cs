using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Authentication.Development;

namespace WebGame.Server.Tests.TestSupport;

internal sealed class DevelopmentApplication : WebApplicationFactory<AppHub> {
	private readonly string _credentialsPath;

	public DevelopmentApplication( string? credentialsPath = null ) {
		_credentialsPath = credentialsPath ?? Path.Combine( AppContext.BaseDirectory, "testing-credentials.json" );
	}

	protected override void ConfigureWebHost( IWebHostBuilder builder ) {
		_ = builder.UseSetting( $"{WebGame.Server.Services.Authentication.AuthenticationOptions.Section}:{DevelopmentAuthenticationOptions.Section}:{nameof( DevelopmentAuthenticationOptions.CredentialsFile )}",
			_credentialsPath );
	}
}
