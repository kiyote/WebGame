using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using WebGame.Server.Groups;
using WebGame.Server.Hubs;
using WebGame.Server.Services;

namespace WebGame.Server;

internal static class Program {
	public static void Main(
		string[] args
	) {
		WebApplicationBuilder builder = WebApplication.CreateBuilder( args );
		_ = builder.Services
			.AddSignalR();
		_ = builder.Services
			.AddGroups()
			.AddServices()
			.AddRazorPages();

		_ = builder.Services
			.AddAuthentication( CookieAuthenticationDefaults.AuthenticationScheme )
			.AddCookie( options => {
				options.LoginPath = "/login";
				options.Cookie.Name = "WebGame.Auth";
				options.Cookie.HttpOnly = true;
				options.Cookie.SameSite = SameSiteMode.Lax;
				options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
					? CookieSecurePolicy.SameAsRequest
					: CookieSecurePolicy.Always;
				if( builder.Environment.IsDevelopment() ) {
					options.ExpireTimeSpan = TimeSpan.FromHours( 1 );
				}
				options.Events.OnValidatePrincipal = context => {
					if( !builder.Environment.IsDevelopment() ) {
						context.RejectPrincipal();
					}
					return Task.CompletedTask;
				};
			} );
		_ = builder.Services.AddAuthorization();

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
		_ = app.MapHub<AppHub>( "/hubs/app" ).RequireAuthorization();

		app.Run();
	}

}
