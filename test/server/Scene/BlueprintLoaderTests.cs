using System.IO.Abstractions;
using WebGame.Game;
using WebGame.Server.Services.BlueprintLoader;

namespace WebGame.Server.Tests.Scene;

public sealed class BlueprintLoaderTests {
	[Test]
	public void Load_PreservesOpenEdgesAndMissingFloors() {
		const string json = """{"id":"test-ship","style":"0A","layout":["+-+ +","|X|  ","+ +-+"]}""";

		BlueprintDefinition loaded = Load( json );

		Assert.Multiple( () => {
			Assert.That( loaded.Id, Is.EqualTo( "test-ship" ) );
			Assert.That( loaded.Blueprint.Style, Is.EqualTo( "0A" ) );
			Assert.That( loaded.Blueprint.IsOccupied( 0, 0 ), Is.True );
			Assert.That( loaded.Blueprint.IsOccupied( 1, 0 ), Is.False );
			Assert.That( loaded.Blueprint.GetWalls( 0, 0 ), Is.EqualTo( WallEdges.North | WallEdges.East | WallEdges.West ) );
			Assert.That( loaded.Blueprint.GetWalls( 1, 0 ), Is.EqualTo( WallEdges.West | WallEdges.South ) );
		} );
	}

	[TestCase( """{"id":"test","style":"01","layout":["+-+","|X","+-+"]}""", "row 2" )]
	[TestCase( """{"id":"test","style":"01","layout":["+-+","|x|","+-+"]}""", "row 2, column 2" )]
	[TestCase( """{"id":"test","style":"00","layout":["+-+","|X|","+-+"]}""", "invalid style" )]
	[TestCase( """{"id":" ","style":"01","layout":["+-+","|X|","+-+"]}""", "non-blank id" )]
	[TestCase( """{"id":"test","style":"01","style":"02","layout":["+-+","|X|","+-+"]}""", "Invalid JSON" )]
	public void Load_ReportsInvalidFiles( string json, string error ) {
		InvalidDataException exception = Assert.Throws<InvalidDataException>( () => Load( json ) )!;
		Assert.That( exception.Message, Does.Contain( Path.GetTempPath() ).And.Contain( error ) );
	}

	private static BlueprintDefinition Load( string json ) {
		string path = Path.GetTempFileName();
		try {
			File.WriteAllText( path, json );
			BlueprintLoader loader = new( new FileSystem() );
			return loader.Load( path );
		} finally {
			File.Delete( path );
		}
	}
}
