namespace WebGame.Game;

/// <summary>
/// Cell-relative directions. Combined flags describe a view of shared walls,
/// not state stored on a cell.
/// </summary>
[Flags]
public enum WallEdges {
	None = 0,
	North = 1 << 0,
	East = 1 << 1,
	South = 1 << 2,
	West = 1 << 3,
	All = North | East | South | West
}
