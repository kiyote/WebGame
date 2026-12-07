export const ChatTextSize = {
  Default: "default",
  Large: "large",
} as const;

export type ChatTextSize = (typeof ChatTextSize)[keyof typeof ChatTextSize];

const CHAT_TEXT_SIZE_KEY = "webgame.options.chatTextSize";

export class ClientOptions {
  private chatTextSize = this.loadChatTextSize();
  private readonly chatTextSizeListeners = new Set<(size: ChatTextSize) => void>();

  getChatTextSize(): ChatTextSize {
    return this.chatTextSize;
  }

  setChatTextSize(size: ChatTextSize): void {
    if (size === this.chatTextSize) return;
    this.chatTextSize = size;
    try {
      window.localStorage.setItem(CHAT_TEXT_SIZE_KEY, size);
    } catch (error) {
      if (!(error instanceof DOMException)) throw error;
      console.warn("Could not save the chat text size.", error);
    }
    for (const listener of this.chatTextSizeListeners) listener(size);
  }

  onChatTextSizeChanged(listener: (size: ChatTextSize) => void): void {
    this.chatTextSizeListeners.add(listener);
  }

  private loadChatTextSize(): ChatTextSize {
    try {
      const value = window.localStorage.getItem(CHAT_TEXT_SIZE_KEY);
      if (value === ChatTextSize.Large || value === ChatTextSize.Default) return value;
      if (value !== null) console.warn("Ignoring an invalid saved chat text size.");
    } catch (error) {
      if (!(error instanceof DOMException)) throw error;
      console.warn("Could not read the saved chat text size.", error);
    }
    return ChatTextSize.Default;
  }
}
