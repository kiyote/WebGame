using Kiyote.Geometry.Topology;
using WebGame.Game;

namespace WebGame.Server.Tests.Game;

public sealed class ShipBlueprintTests {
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
