
namespace WebGame.Server.Services.Authentication.Development;

internal record CredentialEntry(
	string UserId,
	string UserName,
	string PasswordHash,
	DateTimeOffset CreatedOn
);
