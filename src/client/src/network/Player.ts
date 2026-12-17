export interface Player {
  name: string;
  pingMs: number | null;
}

export function isPlayer(value: unknown): value is Player {
  return typeof value === "object" && value !== null
    && "name" in value && typeof value.name === "string"
    && "pingMs" in value && (value.pingMs === null ||
      (typeof value.pingMs === "number" && Number.isInteger(value.pingMs) && value.pingMs >= 0));
}
