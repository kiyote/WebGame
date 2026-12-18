# Spaceship tile art

These are pixel-art PNGs for a spaceship on a 24x24 square grid. The camera
looks straight down from +Z: X is left/right and Y is up/down. Do not use
isometric diamonds or perspective. Keep the sprites bright and readable at
native size, with crisp pixels and restrained wear.

## Floors

- Put floor sprites in [floors](floors/). Fill the entire 24x24 tile with opaque
  pixels so floors can repeat or mix on a 24-pixel grid without gaps.
- Use a narrow shaded edge to suggest a panel seam. For flatter materials, use
  a subtle one-pixel margin rather than a deep bevel.
- Use small scratches or scuffs to suggest wear. Add visible fasteners only
  when they suit the variant.

## Walls

- Put wall sprites in [walls](walls/). Provide one opaque `STYLE-vertical.png`
  (4x24) and one `STYLE-horizontal.png` (24x4). Use the same two-digit
  hexadecimal style ID as the corresponding floor. Do not make combined
  wall-mask sprites.
- Keep strips straight and shade across their thickness, with a brighter
  crown and darker edges, to suggest curvature in Z. Match pixel colors at
  opposite ends so consecutive segments meet cleanly.
- Store and draw each occupied edge once, independent of whether either
  neighboring cell has a floor. A cell's east edge is its neighbor's west
  edge, and its south edge is its neighbor's north edge.
- Provide three opaque 4x4 junction overlays per style: `STYLE-corner.png`,
  `STYLE-tee.png`, and `STYLE-cross.png`. Match the wall strip's palette and
  shading so the overlay reads as part of the wall.

## Placement guide

Use the **cell center** for floors, the **edge midpoint** for wall strips,
and the **grid vertex** for junctions. For a grid starting at `(0, 0)`, the
table uses zero-based `(column, row)` indices. In PixiJS, screen X increases
rightward and screen Y downward.

Both [floors.json](floors/floors.json) and
[walls.json](walls/walls.json) are arrays with one entry per PNG. Each
entry has a `file` path relative to the manifest and pixel offsets `offsetX`
and `offsetY`. Add them to the placement origin to get the sprite's
**top-left corner**, with a PixiJS anchor of `(0, 0)`. Wall strip entries use
`style` and `orientation`; junction entries use `style` and `junctionMask`.
Draw floors first, then wall strips, then junctions.

| Sprite | Size | Origin `(x, y)` | Offset |
| --- | --- | --- | --- |
| Floor | 24x24 | `(24 * column + 12, 24 * row + 12)` | `(-12, -12)` |
| Vertical wall | 4x24 | `(24 * column, 24 * row + 12)` | `(-2, -12)` |
| Horizontal wall | 24x4 | `(24 * column + 12, 24 * row)` | `(-12, -2)` |
| Wall junction | 4x4 | `(24 * column, 24 * row)` | `(-2, -2)` |

The floor grid is `width x height`. The vertical edge grid has `width + 1`
columns; the horizontal edge grid has `height + 1` rows. For example, the
shared wall between cells `(0, 0)` and `(1, 0)` is vertical edge `(1, 0)`:
its midpoint is `(24, 12)` and its sprite starts at `(22, 0)`. A single
cell with north, west, and east walls keeps a 20x22 visible floor.

### Selecting a junction

At vertex `(column, row)`, derive a mask from the occupied segments extending
away from that vertex. Use North `1`, East `2`, South `4`, West `8`. These are
vertex-relative directions, not a floor cell's wall mask. Ignore segments
outside the edge grids.

| Direction | Edge to check |
| --- | --- |
| North | Vertical `(column, row - 1)` |
| East | Horizontal `(column, row)` |
| South | Vertical `(column, row)` |
| West | Horizontal `(column - 1, row)` |

The manifest gives each overlay's unrotated mask: corner `3` (north + east),
tee `11` (north + east + west), and cross `15` (all four). Each clockwise
quarter-turn advances the directions in order N, E, S, W. In PixiJS, put the
sprite at its `(-2, -2)` offset inside a container at the vertex and rotate
the container by `Math.PI / 2` per clockwise turn. Skip the overlay for
straight runs, single ends, and empty vertices. Junctions are derived for
rendering; no extra blueprint state is needed.

## Existing variants

| Number | Floor | Wall |
| --- | --- | --- |
| `01` | [Metal mesh in a thin steel frame, no bolts](floors/01.png) | [Recessed metal grille](walls/01-vertical.png) |
| `02` | [Bright bare steel with corner fasteners](floors/02.png) | [Bare steel with fasteners](walls/02-vertical.png) |
| `03` | [Flatter bare steel, more scratches, no fasteners](floors/03.png) | [Scuffed steel without fasteners](walls/03-vertical.png) |
| `04` | [Matte cream plastic with only a few faint scuffs](floors/04.png) | [Lightly worn cream plastic](walls/04-vertical.png) |

Use two-digit hexadecimal style IDs from `01` through `FF`. Skip `00`,
leaving room for 255 styles. For a new style, use the next unused hexadecimal
ID (for example, `09`, `0A`, `0B`) unless asked to replace one. Add the floor
and both wall orientations plus all three junctions to their respective
manifests and preview them at native size next to existing tiles.
