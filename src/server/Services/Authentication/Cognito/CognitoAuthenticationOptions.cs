
namespace WebGame.Server.Services.Authentication.Cognito;

internal sealed record CognitoAuthenticationOptions(
	string Authority,
	string ClientId,
	string ClientSecret
) {
	public const string Section = "Cognito";
}
