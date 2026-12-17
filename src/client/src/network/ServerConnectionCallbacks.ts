import type { SceneObject } from "./SceneObject.js";
import type { ServerConnectionState } from "./ServerConnectionState.js";

export interface ServerConnectionCallbacks {
  onStateChanged: (state: ServerConnectionState) => void;
  onNotificationChanged: (message: string) => void;
  onSceneChanged: (scene: ReadonlyMap<string, SceneObject>) => void;
  onAveragePingChanged: (milliseconds: number) => void;
}
