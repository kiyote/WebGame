import { Assets, Container, Sprite } from "pixi.js";
import type { Texture } from "pixi.js";
import type { GridPoint, ShipBlueprint } from "../network/ShipBlueprint.js";

const CELL_SIZE = 24;
const HALF_CELL = CELL_SIZE / 2;
const TILE_ROOT = "/images/tiles";
const NORTH = 1, EAST = 2, SOUTH = 4, WEST = 8;

interface TileEntry {
  file: string;
  offsetX: number;
  offsetY: number;
  style?: unknown;
  orientation?: unknown;
  junctionMask?: unknown;
}

interface Tile extends TileEntry {
  texture: Texture;
}

interface TileSet {
  floor: Tile;
  vertical: Tile;
  horizontal: Tile;
  junctions: ReadonlyMap<number, Tile>;
}

interface ShipView {
  signature: string;
  view?: Container;
}

function isTileEntry(value: unknown): value is TileEntry {
  return typeof value === "object" && value !== null
    && "file" in value && typeof value.file === "string"
    && "offsetX" in value && Number.isSafeInteger(value.offsetX)
    && "offsetY" in value && Number.isSafeInteger(value.offsetY);
}

async function loadTile(directory: string, entries: readonly TileEntry[], file: string, match: (entry: TileEntry) => boolean): Promise<Tile> {
  const entry = entries.find(match);
  if (!entry) throw new Error(`Missing ship tile ${file} in ${directory} manifest.`);
  const texture = await Assets.load<Texture>(`${TILE_ROOT}/${directory}/${entry.file}`);
  texture.source.scaleMode = "nearest";
  return { ...entry, texture };
}

function addTile(parent: Container, tile: Tile, x: number, y: number): void {
  const sprite = new Sprite(tile.texture);
  sprite.position.set(x + tile.offsetX, y + tile.offsetY);
  parent.addChild(sprite);
}

export class ShipBlueprintLayer extends Container {
  private readonly ships = new Map<string, ShipView>();
  private readonly tileSets = new Map<string, Promise<TileSet>>();
  private readonly floors: readonly TileEntry[];
  private readonly walls: readonly TileEntry[];

  private constructor(floors: readonly TileEntry[], walls: readonly TileEntry[]) {
    super();
    this.floors = floors;
    this.walls = walls;
    this.label = "Ship blueprints";
    this.eventMode = "none";
    this.scale.set(2);
  }

  static async create(): Promise<ShipBlueprintLayer> {
    const [floors, walls] = await Promise.all([
      Assets.load<unknown>(`${TILE_ROOT}/floors/floors.json`),
      Assets.load<unknown>(`${TILE_ROOT}/walls/walls.json`),
    ]);
    if (!Array.isArray(floors) || !floors.every(isTileEntry) || !Array.isArray(walls) || !walls.every(isTileEntry)) {
      throw new Error("Invalid ship tile manifests.");
    }
    return new ShipBlueprintLayer(floors, walls);
  }

  private getTileSet(style: string): Promise<TileSet> {
    const cached = this.tileSets.get(style);
    if (cached) return cached;
    const pending = this.loadTileSet(style).catch((error: unknown) => {
      this.tileSets.delete(style);
      throw error;
    });
    this.tileSets.set(style, pending);
    return pending;
  }

  private async loadTileSet(style: string): Promise<TileSet> {
    const wall = (orientation: string) =>
      loadTile("walls", this.walls, `${style}-${orientation}.png`,
        entry => entry.style === style && entry.orientation === orientation);
    const [floor, vertical, horizontal, junctions] = await Promise.all([
      loadTile("floors", this.floors, `${style}.png`, entry => entry.file === `${style}.png`),
      wall("vertical"),
      wall("horizontal"),
      Promise.all([3, 11, 15].map(async mask => [
        mask, await loadTile("walls", this.walls, `${style} junction mask ${mask}`,
          entry => entry.style === style && entry.junctionMask === mask),
      ] as const)),
    ]);
    return { floor, vertical, horizontal, junctions: new Map(junctions) };
  }

  setBlueprints(blueprints: ReadonlyMap<string, ShipBlueprint>): void {
    for (const [id, ship] of this.ships) {
      if (blueprints.has(id)) continue;
      ship.view?.destroy({ children: true });
      this.ships.delete(id);
    }
    for (const [id, blueprint] of blueprints) {
      const signature = JSON.stringify(blueprint);
      const previous = this.ships.get(id);
      if (previous?.signature === signature) continue;
      previous?.view?.destroy({ children: true });
      const ship: ShipView = { signature };
      this.ships.set(id, ship);
      void this.renderShip(id, ship, blueprint);
    }
  }

  private async renderShip(id: string, ship: ShipView, blueprint: ShipBlueprint): Promise<void> {
    try {
      const tiles = await this.getTileSet(blueprint.style);
      if (this.ships.get(id) !== ship) return;
      ship.view = this.drawBlueprint(blueprint, tiles);
      this.addChild(ship.view);
    } catch (error) {
      if (this.ships.get(id) === ship) {
        console.error(`Could not draw ship blueprint ${id} with style ${blueprint.style}.`, error);
      }
    }
  }

  layout(width: number, height: number): void {
    this.position.set(Math.round(width / 2), Math.round(height / 2));
  }

  private drawBlueprint(blueprint: ShipBlueprint, tiles: TileSet): Container {
    const view = new Container();
    view.pivot.set(blueprint.width * HALF_CELL, blueprint.height * HALF_CELL);
    for (const { column, row } of blueprint.floors) {
      addTile(view, tiles.floor, column * CELL_SIZE + HALF_CELL, row * CELL_SIZE + HALF_CELL);
    }

    const vertices = new Map<string, GridPoint & { mask: number }>();
    const mark = (column: number, row: number, edge: number): void => {
      const key = `${column},${row}`;
      const vertex = vertices.get(key);
      if (vertex) vertex.mask |= edge;
      else vertices.set(key, { column, row, mask: edge });
    };
    for (const { column, row } of blueprint.verticalWalls) {
      addTile(view, tiles.vertical, column * CELL_SIZE, row * CELL_SIZE + HALF_CELL);
      mark(column, row, SOUTH);
      mark(column, row + 1, NORTH);
    }
    for (const { column, row } of blueprint.horizontalWalls) {
      addTile(view, tiles.horizontal, column * CELL_SIZE + HALF_CELL, row * CELL_SIZE);
      mark(column, row, EAST);
      mark(column + 1, row, WEST);
    }
    for (const { column, row, mask } of vertices.values()) {
      let baseMask = mask;
      for (let turns = 0; turns < 4; turns++) {
        const tile = tiles.junctions.get(baseMask);
        if (tile) {
          const junction = new Container();
          junction.position.set(column * CELL_SIZE, row * CELL_SIZE);
          junction.rotation = turns * Math.PI / 2;
          addTile(junction, tile, 0, 0);
          view.addChild(junction);
          break;
        }
        baseMask = (baseMask >> 1) | ((baseMask & NORTH) << 3);
      }
    }
    return view;
  }
}
