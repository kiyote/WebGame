using WebGame.Game;

namespace WebGame.Server.Scene.Blueprints;

internal sealed class ShipBlueprintManager : IShipBlueprintManager {
	private readonly ISceneState _scene;

	public ShipBlueprintManager( ISceneState scene ) {
		_scene = scene;
	}

	public void Attach( string id, ShipBlueprint blueprint ) {
		List<GridPoint> floors = [];
		List<GridPoint> verticalWalls = [];
		List<GridPoint> horizontalWalls = [];
		for( int row = 0; row < blueprint.Height; row++ ) {
			for( int column = 0; column < blueprint.Width; column++ ) {
				if( blueprint.IsOccupied( column, row ) ) {
					floors.Add( new GridPoint( column, row ) );
				}
				if( blueprint.HasWall( column, row, WallEdges.West ) ) {
					verticalWalls.Add( new GridPoint( column, row ) );
				}
				if( blueprint.HasWall( column, row, WallEdges.North ) ) {
					horizontalWalls.Add( new GridPoint( column, row ) );
				}
				if( column == blueprint.Width - 1 && blueprint.HasWall( column, row, WallEdges.East ) ) {
					verticalWalls.Add( new GridPoint( column + 1, row ) );
				}
				if( row == blueprint.Height - 1 && blueprint.HasWall( column, row, WallEdges.South ) ) {
					horizontalWalls.Add( new GridPoint( column, row + 1 ) );
				}
			}
		}
		_scene.Set( id, "shipBlueprint", new {
			blueprint.Width,
			blueprint.Height,
			blueprint.Style,
			Floors = floors,
			VerticalWalls = verticalWalls,
			HorizontalWalls = horizontalWalls
		} );
	}

	private sealed record GridPoint( int Column, int Row );
}
