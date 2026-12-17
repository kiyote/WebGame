using System.IO.Abstractions;
using System.Security.Claims;
using System.Text.Json;
using Isopoh.Cryptography.Argon2;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace WebGame.Server.Services.Authentication.Development;

internal sealed class DevelopmentAuthenticationService : IDevelopmentAuthenticationService {

	private readonly DevelopmentAuthenticationOptions _options;
	private readonly IFileSystem _fileSystem;
	private readonly ILogger<DevelopmentAuthenticationService> _logger;
	private readonly Lock _credentialsLock = new Lock();

	public DevelopmentAuthenticationService(
		DevelopmentAuthenticationOptions options,
		IFileSystem fileSystem,
		ILogger<DevelopmentAuthenticationService> logger
	) {
		_options = options;
		_fileSystem = fileSystem;
		_logger = logger;
	}

	public ClaimsPrincipal? Authenticate(
		string userName,
		string password
	) {
		if( string.IsNullOrWhiteSpace( userName )
			|| userName.Length > 64
		) {
			return null;
		}

		string name = userName.Trim();
		CredentialEntry? entry;
		lock( _credentialsLock ) {
			entry = FindCredential( ReadCredentials(), name );
		}
		if( entry is null ) {
			return null;
		}
		if( entry.PasswordHash is null
			|| !entry.PasswordHash.StartsWith( "$argon2id$v=19$", StringComparison.Ordinal )
		) {
			throw new InvalidOperationException( "Development credentials must use Argon2id v19 password hashes." );
		}
		if( !Argon2.Verify( entry.PasswordHash, password ) ) {
			return null;
		}

		return CreatePrincipal( entry );
	}

	public ClaimsPrincipal? Register(
		string userName,
		string password
	) {
		string name = userName.Trim();
		lock( _credentialsLock ) {
			CredentialEntry[] credentials = ReadCredentials();
			if( FindCredential( credentials, name ) is not null ) {
				return null;
			}

			string hash = Argon2.Hash( password, timeCost: 2, memoryCost: 19456, parallelism: 1,
				type: Argon2Type.HybridAddressing );
			CredentialEntry entry = new CredentialEntry( Guid.NewGuid().ToString( "N" ), name, hash, DateTimeOffset.UtcNow );
			WriteCredentials( [ .. credentials, entry ] );
			return CreatePrincipal( entry );
		}
	}

	private CredentialEntry[] ReadCredentials() {
		string json;
		try {
			json = _fileSystem.File.ReadAllText( _options.CredentialsFile );
		} catch( IOException exception ) when( exception is FileNotFoundException or DirectoryNotFoundException ) {
			_logger.MissingDevelopmentCredentials( exception );
			return [];
		}
		return JsonSerializer.Deserialize<CredentialEntry[]>( json )
			?? throw new InvalidOperationException( "The development credentials file must contain an array." );
	}

	private void WriteCredentials(
		CredentialEntry[] credentials
	) {
		string path = _fileSystem.Path.GetFullPath( _options.CredentialsFile );
		string directory = _fileSystem.Path.GetDirectoryName( path )
			?? throw new InvalidOperationException( "The development credentials path must name a file." );
		string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
		FileStreamOptions options = new FileStreamOptions {
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write
		};
		if( OperatingSystem.IsWindows() ) {
			_ = _fileSystem.Directory.CreateDirectory( directory );
		} else {
			_ = _fileSystem.Directory.CreateDirectory( directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}
		try {
			using( Stream file = _fileSystem.FileStream.New( temporaryPath, options ) ) {
				JsonSerializer.Serialize( file, credentials );
			}
			_fileSystem.File.Move( temporaryPath, path, overwrite: true );
		} finally {
			if( _fileSystem.File.Exists( temporaryPath ) ) {
				_fileSystem.File.Delete( temporaryPath );
			}
		}
	}

	private static CredentialEntry? FindCredential(
		CredentialEntry[] credentials,
		string name
	) {
		return credentials.FirstOrDefault( entry => entry.UserName.Equals( name, StringComparison.OrdinalIgnoreCase ) );
	}

	private static ClaimsPrincipal CreatePrincipal(
		CredentialEntry entry
	) {
		ClaimsIdentity identity = new ClaimsIdentity(
			[
				new Claim( ClaimTypes.NameIdentifier, entry.UserId ),
				new Claim( ClaimTypes.Name, entry.UserName )
			],
			CookieAuthenticationDefaults.AuthenticationScheme );
		return new ClaimsPrincipal( identity );
	}
}
