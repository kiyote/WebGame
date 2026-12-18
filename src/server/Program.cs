using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Hubs;
using WebGame.Server.Middleware;
using WebGame.Server.Scene;
using WebGame.Server.Scene.Blueprints;
using WebGame.Server.Scene.Chat;
using WebGame.Server.Scene.Players;
using WebGame.Server.Services.Authentication;
using WebGame.Server.Services.BlueprintLoader;
using WebGame.Server.Services.Chat;

namespace WebGame.Server;

internal static class Program {
	public static void Main( string[] args ) {
		try {
			Run( args );
		} catch( Exception exception ) when( exception is not HostAbortedException ) {
			using ILoggerFactory logging = LoggerFactory.Create( builder => builder.AddConsole() );
			logging.CreateLogger( typeof( Program ).ToString() ).UnhandledHostException( exception );
			throw;
		}
	}

	private static void Run( string[] args ) {
		WebApplicationBuilder builder = WebApplication.CreateBuilder( args );
		_ = builder.Services
			.AddSingleton( TimeProvider.System )
			.AddSingleton<RequestExceptionLoggingMiddleware>()
			.AddSingleton<HubExceptionLoggingFilter>()
			.AddSingleton<HubRateLimitFilter>()
			.AddSignalR( options => {
				options.AddFilter<HubExceptionLoggingFilter>();
				options.AddFilter<HubRateLimitFilter>();
			} );
		_ = builder.Services
			.AddRazorPages();

		_ = builder.Services
			.AddEmojiChatProcessor()
			.AddBlueprintLoader()
			.AddSingleton<ISceneState, SceneState>()
			.AddSingleton<IShipBlueprintManager, ShipBlueprintManager>()
			.AddSingleton<ISceneNotifications, SceneNotifications>()
			.AddSingleton<IChatManager, ChatManager>()
			.AddSingleton<IClientChatHandler, ClientChatHandler>()
			.AddSingleton<IPlayerManager, PlayerManager>()
			.AddAuthentication(
				builder.Configuration
			);

		WebApplication app = builder.Build();
		if( app.Environment.IsDevelopment() ) {
			string path = Path.Combine( AppContext.BaseDirectory, "Assets", "Blueprints", "demo.json" );
			BlueprintDefinition demo = app.Services.GetRequiredService<IBlueprintLoader>().Load( path );
			app.Services.GetRequiredService<IShipBlueprintManager>().Attach( demo.Id, demo.Blueprint );
		}
		_ = app.UseMiddleware<RequestExceptionLoggingMiddleware>()
			.UseRouting()
			.UseAuthentication()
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
