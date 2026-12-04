
namespace WebGame.Server.Services.Authentication;

internal sealed record AuthenticationOptions(
	string Provider
) {
	public const string Section = "Authentication";
}
