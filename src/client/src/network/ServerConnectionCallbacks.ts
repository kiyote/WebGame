import type { ChatMessage } from "./ChatMessage.js";
import type { ServerConnectionState } from "./ServerConnectionState.js";

export interface ServerConnectionCallbacks {
  onStateChanged: (state: ServerConnectionState) => void;
  onNotificationChanged: (message: string) => void;
  onChatMessage: (payload: ChatMessage) => void;
  onAveragePingChanged: (milliseconds: number) => void;
}
