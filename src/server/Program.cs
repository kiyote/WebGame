using WebGame.Server.Hubs;

namespace WebGame.Server;

public class Program {
	public static void Main(
		string[] args
	) {
		WebApplicationBuilder builder = WebApplication.CreateBuilder( args );
		_ = ConfigureServices( builder.Services );

		WebApplication app = builder.Build();
		_ = app.UseDefaultFiles();
		_ = app.UseStaticFiles();

		_ = app.MapGet( "/api/health", () => Results.Ok( new { status = "ok" } ) );
		_ = app.MapHub<GameHub>( "/hubs/game" );

		app.Run();
	}

	private static IServiceCollection ConfigureServices(
		IServiceCollection services
	) {
		_ = services.AddSignalR();

		return services;
	}

}
