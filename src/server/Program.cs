using WebGame.Server.Groups;
using WebGame.Server.Hubs;

namespace WebGame.Server;

public class Program {
	public static void Main(
		string[] args
	) {
		WebApplicationBuilder builder = WebApplication.CreateBuilder( args );
		_ = builder.Services
			.AddSignalR();
		_ = builder.Services
			.AddGroups();

		WebApplication app = builder.Build();
		_ = app
			.UseDefaultFiles();

		// Disable caching in Development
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
		_ = app.MapHub<AppHub>( "/hubs/app" );

		app.Run();
	}

}
