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

- Put wall sprites in [walls](walls/). Use the same two-digit filename as the
  corresponding floor so the materials and details read as a set.
- Draw walls as fully opaque 12x24 sprites with no transparent padding. The
  unrotated wall fills the right half of its cell and runs straight along Y;
  its silhouette must not bow, taper, or shift left or right.
- Suggest a rounded cross-section in Z with color across X: use a brighter
  crown and darker edges. The shading, not the outline, creates the curve.
  Keep the first and last rows identical so walls stack vertically without a
  visible break.

## Placement guide

Store one **center point** per cell and use it as the shared origin for all
layers. If the grid starts at screen pixel `(0, 0)`, the center of
`(column, row)` is `(12 + 24 * column, 12 + 24 * row)`. In PixiJS, screen X
increases rightward and screen Y downward.

Both [floors/tiles.json](floors/tiles.json) and
[walls/tiles.json](walls/tiles.json) are arrays with one entry per PNG. Each
entry has a `file` path relative to the manifest and pixel offsets `offsetX`
and `offsetY`. These offsets position the sprite's **top-left corner**, so use
a PixiJS anchor of `(0, 0)` for both layers.

| Sprite | Size | Offset from cell center | Top-left at center `(12, 12)` |
| --- | --- | --- | --- |
| Floor | 24x24 | `(-12, -12)` | `(0, 0)` |
| Right wall | 12x24 | `(0, -12)` | `(12, 0)` |

To place a wall on another side, put the sprite at its manifest offset inside
a PixiJS container positioned at the cell center. Rotate the container, not
the sprite around its top-left corner: `Math.PI / 2` for bottom, `Math.PI` for
left, and `-Math.PI / 2` for top. The wall fills the named half **inside** the
cell; it does not straddle the boundary between two cells.

## Existing variants

| Number | Floor | Wall |
| --- | --- | --- |
| `01` | [Metal mesh in a thin steel frame, no bolts](floors/01.png) | [Recessed metal grille](walls/01.png) |
| `02` | [Bright bare steel with corner fasteners](floors/02.png) | [Bare steel with fasteners](walls/02.png) |
| `03` | [Flatter bare steel, more scratches, no fasteners](floors/03.png) | [Scuffed steel without fasteners](walls/03.png) |
| `04` | [Matte cream plastic with only a few faint scuffs](floors/04.png) | [Lightly worn cream plastic](walls/04.png) |

Use two-digit hexadecimal filenames from `01.png` through `FF.png`. Skip
`00.png`, leaving room for 255 variants per layer. For a new variant, use the
next unused hexadecimal ID (for example, `09.png`, `0A.png`, `0B.png`) unless
asked to replace one. Add each new sprite to its layer's placement manifest
and preview it at native size next to existing tiles.
