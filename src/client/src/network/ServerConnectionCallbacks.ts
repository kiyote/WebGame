import type { ServerConnectionState } from "./ServerConnectionState.js";

export interface ServerConnectionCallbacks {
  onStateChanged: (state: ServerConnectionState) => void;
  onNotificationChanged: (message: string) => void;
}
