
using WebGame.Server.Services.Chat;

internal static class ExtensionMethods {

	public static IServiceCollection AddEmojiChatProcessor(
		this IServiceCollection services
	) {
		return services.AddSingleton<IChatMessageProcessor, ChatMessageProcessor>();
	}
}
