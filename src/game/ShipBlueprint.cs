using Kiyote.Geometry.Topology;

namespace WebGame.Game;

public sealed class ShipBlueprint : IGridSource<ShipCell> {
	private readonly DenseGridSource<ShipCell> _grid;

	public ShipBlueprint( int width, int height ) {
		_grid = new DenseGridSource<ShipCell>( width, height );
	}

	public int Width => _grid.Width;

	public int Height => _grid.Height;

	public GridSourceOwnership Ownership => _grid.Ownership;

	public ReadOnlySpan<CellRun> GetOccupiedRuns( int row ) {
		return _grid.GetOccupiedRuns( row );
	}

	public bool IsOccupied( int column, int row ) {
		return _grid.IsOccupied( column, row );
	}

	public ref ShipCell GetCell( int column, int row ) {
		return ref _grid.GetCell( column, row );
	}

	public bool TryGetRow( int row, out Span<ShipCell> cells ) {
		return _grid.TryGetRow( row, out cells );
	}

	public bool TrySetCell( int column, int row, in ShipCell cell ) {
		return _grid.TrySetCell( column, row, in cell );
	}

	public bool TryClearCell( int column, int row ) {
		return _grid.TryClearCell( column, row );
	}
}
