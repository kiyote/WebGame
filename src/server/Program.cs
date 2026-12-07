using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;
using WebGame.Server.Services.Authentication;

namespace WebGame.Server;

internal static class Program {
	public static void Main(
		string[] args
	) {
		WebApplicationBuilder builder = WebApplication.CreateBuilder( args );
		_ = builder.Services
			.AddSingleton( TimeProvider.System )
			.AddSingleton<HubRateLimitFilter>()
			.AddSignalR( options => options.AddFilter<HubRateLimitFilter>() );
		_ = builder.Services
			.AddRazorPages();

		_ = builder.Services
			.AddGroups()
			.AddAuthentication(
				builder.Configuration
			);

		WebApplication app = builder.Build();
		_ = app.UseAuthentication()
			.UseAuthorization()
			.Use( async ( context, next ) => {
				// Static-file middleware doesn't enforce endpoint authorization.
				if( context.Request.Path == "/" ||
					context.Request.Path.Equals( "/index.html", StringComparison.OrdinalIgnoreCase )
				) {
					if( app.Environment.IsDevelopment() ) {
						context.Response.Headers.CacheControl = "no-store";
					}
					if( context.User.Identity?.IsAuthenticated != true ) {
						await context.ChallengeAsync();
						return;
					}
				}
				await next( context );
			} )
			.UseDefaultFiles();

		// Disable caching in Development - primarily for non-login files like CSS and JS
		if( app.Environment.IsDevelopment() ) {
			StaticFileOptions staticFileOptions = new StaticFileOptions {
				OnPrepareResponse = context => {
					context.Context.Response.Headers.CacheControl = "no-store";
				}
			};
			_ = app.UseStaticFiles( staticFileOptions );
		} else {
			_ = app.UseStaticFiles();
		}

		_ = app.MapGet( "/api/health", () => Results.Ok( new { status = "ok" } ) );
		_ = app.MapRazorPages();
		_ = app.MapHub<AppHub>( "/hubs/app" ).RequireAuthorization( "Hub" ); // Services.ExtensionMethods.HubAuthorizationPolicy

		app.Run();
	}

}
