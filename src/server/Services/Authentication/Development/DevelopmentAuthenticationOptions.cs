
namespace WebGame.Server.Services.Authentication.Development;

internal sealed record DevelopmentAuthenticationOptions(
	string CredentialsFile
) {
	public const string Section = "Development";
}
