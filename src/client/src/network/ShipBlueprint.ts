export interface GridPoint {
  column: number;
  row: number;
}

export interface ShipBlueprint {
  width: number;
  height: number;
  style: string;
  floors: GridPoint[];
  verticalWalls: GridPoint[];
  horizontalWalls: GridPoint[];
}

function isInteger(value: unknown): value is number {
  return typeof value === "number" && Number.isSafeInteger(value);
}

function areGridPoints(value: unknown, columns: number, rows: number): value is GridPoint[] {
  return Array.isArray(value) && value.every(point =>
    typeof point === "object" && point !== null
    && isInteger(point.column) && point.column >= 0 && point.column < columns
    && isInteger(point.row) && point.row >= 0 && point.row < rows);
}

export function isShipBlueprint(value: unknown): value is ShipBlueprint {
  return typeof value === "object" && value !== null
    && "width" in value && isInteger(value.width) && value.width > 0
    && "height" in value && isInteger(value.height) && value.height > 0
    && "style" in value && typeof value.style === "string" && value.style.length === 2
    && value.style !== "00" && /^[0-9A-F]{2}$/.test(value.style)
    && "floors" in value && areGridPoints(value.floors, value.width, value.height)
    && "verticalWalls" in value && areGridPoints(value.verticalWalls, value.width + 1, value.height)
    && "horizontalWalls" in value && areGridPoints(value.horizontalWalls, value.width, value.height + 1);
}
