using Kiyote.Geometry.Topology;

namespace WebGame.Game;

public sealed class ShipBlueprint : IGridSource<ShipCell> {
	private readonly DenseGridSource<ShipCell> _grid;
	private readonly bool[] _verticalWalls;
	private readonly bool[] _horizontalWalls;

	public ShipBlueprint( int width, int height ) : this( width, height, "01" ) {
	}

	public ShipBlueprint( int width, int height, string style ) {
		ArgumentNullException.ThrowIfNull( style );
		if( style.Length != 2 || style == "00" || !IsHexDigit( style[0] ) || !IsHexDigit( style[1] ) ) {
			throw new ArgumentException( "Specify a two-digit uppercase hexadecimal tile style from 01 through FF.", nameof( style ) );
		}

		Style = style;
		_grid = new DenseGridSource<ShipCell>( width, height );
		_verticalWalls = new bool[checked( ( width + 1 ) * height )];
		_horizontalWalls = new bool[checked( width * ( height + 1 ) )];
	}

	public int Width => _grid.Width;

	public int Height => _grid.Height;

	public string Style { get; }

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

	/// <summary>
	/// Reads a single edge of an in-bounds cell, whether or not it has a floor.
	/// </summary>
	public bool HasWall( int column, int row, WallEdges edge ) {
		return GetWall( column, row, edge );
	}

	/// <summary>
	/// Sets a single shared edge, including exterior edges along the grid bounds.
	/// </summary>
	public void SetWall( int column, int row, WallEdges edge, bool hasWall ) {
		GetWall( column, row, edge ) = hasWall;
	}

	public WallEdges GetWalls( int column, int row ) {
		WallEdges walls = WallEdges.None;
		if( HasWall( column, row, WallEdges.North ) ) {
			walls |= WallEdges.North;
		}
		if( HasWall( column, row, WallEdges.East ) ) {
			walls |= WallEdges.East;
		}
		if( HasWall( column, row, WallEdges.South ) ) {
			walls |= WallEdges.South;
		}
		if( HasWall( column, row, WallEdges.West ) ) {
			walls |= WallEdges.West;
		}
		return walls;
	}

	private static bool IsHexDigit( char digit ) {
		return digit is ( >= '0' and <= '9' ) or ( >= 'A' and <= 'F' );
	}

	private ref bool GetWall( int column, int row, WallEdges edge ) {
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual( (uint)column, (uint)Width, nameof( column ) );
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual( (uint)row, (uint)Height, nameof( row ) );
		switch( edge ) {
			case WallEdges.North:
				return ref _horizontalWalls[( row * Width ) + column];
			case WallEdges.East:
				return ref _verticalWalls[( row * ( Width + 1 ) ) + column + 1];
			case WallEdges.South:
				return ref _horizontalWalls[( ( row + 1 ) * Width ) + column];
			case WallEdges.West:
				return ref _verticalWalls[( row * ( Width + 1 ) ) + column];
			default:
				throw new ArgumentOutOfRangeException( nameof( edge ), edge, "Specify exactly one wall edge." );
		}
	}
}
