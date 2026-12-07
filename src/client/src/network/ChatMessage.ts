export interface ChatMessage {
  sender: string | null;
  message: string;
  severity?: string;
}

export function isChatMessage(payload: unknown): payload is ChatMessage {
  return typeof payload === "object" && payload !== null
    && "sender" in payload && (typeof payload.sender === "string" || payload.sender === null)
    && "message" in payload && typeof payload.message === "string"
    && (!("severity" in payload) || typeof payload.severity === "string");
}
