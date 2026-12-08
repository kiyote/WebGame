export const ChatTextSize = {
  Default: "default",
  Large: "large",
} as const;

export type ChatTextSize = (typeof ChatTextSize)[keyof typeof ChatTextSize];

export const ChatWindowSize = {
  Default: "default",
  Wide: "wide",
} as const;

export type ChatWindowSize = (typeof ChatWindowSize)[keyof typeof ChatWindowSize];

const CHAT_TEXT_SIZE_KEY = "webgame.options.chatTextSize";
const CHAT_WINDOW_SIZE_KEY = "webgame.options.chatWindowSize";

export class ClientOptions {
  private chatTextSize = this.loadSize(CHAT_TEXT_SIZE_KEY, "chat text size", ChatTextSize.Default, ChatTextSize.Large);
  private chatWindowSize = this.loadSize(CHAT_WINDOW_SIZE_KEY, "chat window size", ChatWindowSize.Default, ChatWindowSize.Wide);
  private readonly chatTextSizeListeners = new Set<(size: ChatTextSize) => void>();
  private readonly chatWindowSizeListeners = new Set<(size: ChatWindowSize) => void>();

  getChatTextSize(): ChatTextSize {
    return this.chatTextSize;
  }

  setChatTextSize(size: ChatTextSize): void {
    if (size === this.chatTextSize) return;
    this.chatTextSize = size;
    this.saveSize(CHAT_TEXT_SIZE_KEY, "chat text size", size);
    for (const listener of this.chatTextSizeListeners) listener(size);
  }

  onChatTextSizeChanged(listener: (size: ChatTextSize) => void): void {
    this.chatTextSizeListeners.add(listener);
  }

  getChatWindowSize(): ChatWindowSize {
    return this.chatWindowSize;
  }

  setChatWindowSize(size: ChatWindowSize): void {
    if (size === this.chatWindowSize) return;
    this.chatWindowSize = size;
    this.saveSize(CHAT_WINDOW_SIZE_KEY, "chat window size", size);
    for (const listener of this.chatWindowSizeListeners) listener(size);
  }

  onChatWindowSizeChanged(listener: (size: ChatWindowSize) => void): void {
    this.chatWindowSizeListeners.add(listener);
  }

  private saveSize(key: string, label: string, size: string): void {
    try {
      window.localStorage.setItem(key, size);
    } catch (error) {
      if (!(error instanceof DOMException)) throw error;
      console.warn(`Could not save the ${label}.`, error);
    }
  }

  private loadSize<T extends string>(key: string, label: string, defaultSize: T, alternateSize: T): T {
    try {
      const value = window.localStorage.getItem(key);
      if (value === defaultSize) return defaultSize;
      if (value === alternateSize) return alternateSize;
      if (value !== null) console.warn(`Ignoring an invalid saved ${label}.`);
    } catch (error) {
      if (!(error instanceof DOMException)) throw error;
      console.warn(`Could not read the saved ${label}.`, error);
    }
    return defaultSize;
  }
}
