using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebGame.Game;

namespace WebGame.Server.Services.BlueprintLoader;

internal sealed class BlueprintLoader : IBlueprintLoader {
	private static readonly JsonSerializerOptions JsonOptions = new() {
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
		AllowDuplicateProperties = false
	};
	private readonly IFileSystem _fileSystem;

	public BlueprintLoader( IFileSystem fileSystem ) {
		_fileSystem = fileSystem;
	}

	public BlueprintDefinition Load( string path ) {
		BlueprintFile? file;
		try {
			using Stream input = _fileSystem.File.OpenRead( path );
			file = JsonSerializer.Deserialize<BlueprintFile>( input, JsonOptions );
		} catch( IOException exception ) {
			throw new IOException( $"Could not read blueprint '{path}': {exception.Message}", exception );
		} catch( JsonException exception ) {
			throw new InvalidDataException( $"Invalid JSON in blueprint '{path}': {exception.Message}", exception );
		}

		if( file is null || string.IsNullOrWhiteSpace( file.Id ) ) {
			throw new InvalidDataException( $"Blueprint '{path}' requires a non-blank id." );
		}
		if( file.Style is null ) {
			throw new InvalidDataException( $"Blueprint '{path}' requires a style." );
		}
		return new BlueprintDefinition( file.Id, ParseLayout( file.Layout, file.Style, path ) );
	}

	private static ShipBlueprint ParseLayout( string?[]? layout, string style, string path ) {
		if( layout is null || layout.Length < 3 || ( layout.Length % 2 ) == 0 ) {
			throw new InvalidDataException( $"Blueprint '{path}' layout must have an odd number of rows (at least 3)." );
		}
		int lineWidth = layout[0]?.Length ?? 0;
		if( lineWidth < 3 || ( lineWidth % 2 ) == 0 ) {
			throw new InvalidDataException( $"Blueprint '{path}' layout row 1 must have an odd number of characters (at least 3)." );
		}

		ShipBlueprint blueprint;
		try {
			blueprint = new ShipBlueprint( lineWidth / 2, layout.Length / 2, style );
		} catch( ArgumentException exception ) when( exception.ParamName == nameof( style ) ) {
			throw new InvalidDataException( $"Blueprint '{path}' has an invalid style: {exception.Message}", exception );
		}
		for( int y = 0; y < layout.Length; y++ ) {
			string? line = layout[y];
			if( line is null || line.Length != lineWidth ) {
				throw new InvalidDataException( $"Blueprint '{path}' layout row {y + 1} must have exactly {lineWidth} characters." );
			}
			for( int x = 0; x < line.Length; x++ ) {
				char required = ( x % 2, y % 2 ) switch {
					(0, 0) => '+',
					(1, 0) => '-',
					(0, 1) => '|',
					_ => 'X'
				};
				char symbol = line[x];
				if( symbol != required && ( required == '+' || symbol != ' ' ) ) {
					string expected = required == '+' ? "'+'" : $"'{required}' or a space";
					throw new InvalidDataException( $"Blueprint '{path}' layout row {y + 1}, column {x + 1}: expected {expected}." );
				}
				ApplySymbol( blueprint, x / 2, y / 2, symbol );
			}
		}
		return blueprint;
	}

	private static void ApplySymbol( ShipBlueprint blueprint, int column, int row, char symbol ) {
		switch( symbol ) {
			case 'X':
				_ = blueprint.TrySetCell( column, row, default );
				break;
			case '-':
				if( row == blueprint.Height ) {
					blueprint.SetWall( column, row - 1, WallEdges.South, true );
				} else {
					blueprint.SetWall( column, row, WallEdges.North, true );
				}
				break;
			case '|':
				if( column == blueprint.Width ) {
					blueprint.SetWall( column - 1, row, WallEdges.East, true );
				} else {
					blueprint.SetWall( column, row, WallEdges.West, true );
				}
				break;
		}
	}

	private sealed record BlueprintFile( string? Id, string? Style, string?[]? Layout );
}
