export interface SceneObject {
  id: string;
  kind: string;
  data: unknown;
}

export function isSceneObject(value: unknown): value is SceneObject {
  return typeof value === "object" && value !== null
    && "id" in value && typeof value.id === "string" && value.id.length > 0
    && "kind" in value && typeof value.kind === "string" && value.kind.length > 0
    && "data" in value;
}
