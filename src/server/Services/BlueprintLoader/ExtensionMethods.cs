using System.IO.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace WebGame.Server.Services.BlueprintLoader;

internal static class ExtensionMethods {
	public static IServiceCollection AddBlueprintLoader(
		this IServiceCollection services
	) {
		services.TryAddSingleton<IFileSystem, FileSystem>();
		return services.AddSingleton<IBlueprintLoader, BlueprintLoader>();
	}
}
