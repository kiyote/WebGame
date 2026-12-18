using Kiyote.Geometry.Topology;
using WebGame.Game;

namespace WebGame.Server.Tests.Game;

public sealed class ShipBlueprintTests {
	[TestCase( WallEdges.East, 1, 0, WallEdges.West )]
	[TestCase( WallEdges.South, 0, 1, WallEdges.North )]
	public void SharedWall_CanBeReadAndClearedFromEitherCell(
		WallEdges edge,
		int neighborColumn,
		int neighborRow,
		WallEdges neighborEdge
	) {
		ShipBlueprint blueprint = new( 2, 2 );
		Assert.That( blueprint.TrySetCell( 0, 0, default ), Is.True );
		Assert.That( blueprint.TrySetCell( neighborColumn, neighborRow, default ), Is.True );

		blueprint.SetWall( 0, 0, edge, true );
		Assert.That( blueprint.GetWalls( neighborColumn, neighborRow ), Is.EqualTo( neighborEdge ) );
		Assert.That( blueprint.IsOccupied( neighborColumn, neighborRow ), Is.True );

		blueprint.SetWall( neighborColumn, neighborRow, neighborEdge, false );
		Assert.That( blueprint.HasWall( 0, 0, edge ), Is.False );
	}

	[Test]
	public void ExteriorWalls_AreIndependentOfFloorOccupancyAndEachOther() {
		ShipBlueprint blueprint = new( 1, 1 );
		blueprint.SetWall( 0, 0, WallEdges.North, true );
		blueprint.SetWall( 0, 0, WallEdges.East, true );
		blueprint.SetWall( 0, 0, WallEdges.West, true );
		Assert.That( blueprint.IsOccupied( 0, 0 ), Is.False );

		Assert.That( blueprint.TrySetCell( 0, 0, default ), Is.True );
		Assert.That( blueprint.GetWalls( 0, 0 ), Is.EqualTo( WallEdges.North | WallEdges.East | WallEdges.West ) );
		Assert.That( blueprint.TryClearCell( 0, 0 ), Is.True );
		Assert.That( blueprint.GetWalls( 0, 0 ), Is.EqualTo( WallEdges.North | WallEdges.East | WallEdges.West ) );
	}

	[Test]
	public void WallAccess_RejectsOutOfBoundsCellsAndCombinedDirections() {
		ShipBlueprint blueprint = new( 2, 2 );
		Assert.Throws<ArgumentOutOfRangeException>( () => blueprint.HasWall( -1, 0, WallEdges.East ) );
		Assert.Throws<ArgumentOutOfRangeException>( () => blueprint.SetWall( 0, 0, WallEdges.North | WallEdges.East, true ) );
	}

	[Test]
	public void OccupiedRuns_TrackEditsInBlueprintCoordinates() {
		IGridSource<ShipCell> blueprint = new ShipBlueprint( 4, 2 );
		Assert.That( blueprint.IsOccupied( 1, 1 ), Is.False );

		Assert.That( blueprint.TrySetCell( 0, 1, default ), Is.True );
		Assert.That( blueprint.TrySetCell( 1, 1, default ), Is.True );
		Assert.That( blueprint.TrySetCell( 3, 1, default ), Is.True );
		Assert.That( blueprint.GetOccupiedRuns( 1 ).ToArray(),
			Is.EqualTo( new[] { new CellRun( 0, 1, 2 ), new CellRun( 3, 1, 1 ) } ) );

		Assert.That( blueprint.TryClearCell( 1, 1 ), Is.True );
		Assert.That( blueprint.IsOccupied( 1, 1 ), Is.False );
		Assert.That( blueprint.GetOccupiedRuns( 1 ).ToArray(),
			Is.EqualTo( new[] { new CellRun( 0, 1, 1 ), new CellRun( 3, 1, 1 ) } ) );
		Assert.That( blueprint.GetOccupiedRuns( 0 ).ToArray(), Is.Empty );
	}

	[Test]
	public void OutOfBoundsLocations_CannotBeOccupiedOrAccessed() {
		IGridSource<ShipCell> blueprint = new ShipBlueprint( 4, 2 );

		Assert.That( blueprint.TrySetCell( 4, 1, default ), Is.False );
		Assert.That( blueprint.TryClearCell( 0, 2 ), Is.False );
		Assert.That( blueprint.IsOccupied( -1, 1 ), Is.False );
		Assert.That( blueprint.TryGetRow( 2, out _ ), Is.False );
		Assert.Throws<ArgumentOutOfRangeException>( () => blueprint.GetCell( 4, 1 ) );
	}
}
