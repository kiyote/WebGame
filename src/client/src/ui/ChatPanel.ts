import { FancyButton, Input, ScrollBox } from "@pixi/ui";
import { Container, Graphics, Rectangle, Text } from "pixi.js";
import type { FederatedPointerEvent } from "pixi.js";
import type { ChatMessage } from "../network/ChatMessage.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";
import { ChatTextSize } from "./ClientOptions.js";

const HISTORY_LIMIT = 100;
const MESSAGE_LIMIT = 500;
const PANEL_WIDTH = 384;
const PANEL_HEIGHT = 284;
const PADDING = 12;
const HISTORY_WIDTH = PANEL_WIDTH - 2 * PADDING;
const HISTORY_HEIGHT = 180;
const SCROLLBAR_INSET = 4;
const SCROLLBAR_WIDTH = 8;
const SCROLLBAR_HEIGHT = HISTORY_HEIGHT - 2 * SCROLLBAR_INSET;
const MIN_THUMB_HEIGHT = 20;
const HISTORY_LEFT_PADDING = 8;
const HISTORY_RIGHT_PADDING = SCROLLBAR_INSET + SCROLLBAR_WIDTH + 8;
const ROW_GAP = 3;
const INPUT_WIDTH = 280;
const INPUT_HEIGHT = 36;
const CHAT_FONT_SIZE = 15;
const STATUS_FONT_SIZE = 13;

class ChatInput extends Input {
  constructor(submit: () => void) {
    super({
      bg: new Graphics().roundRect(0, 0, INPUT_WIDTH, INPUT_HEIGHT, 6).fill("#111827").stroke("#4b5563"),
      textStyle: { fontFamily: "system-ui", fontSize: CHAT_FONT_SIZE, fill: "#f9fafb" },
      padding: 8,
      placeholder: "Type a message",
      maxLength: MESSAGE_LIMIT,
      addMask: true,
      inputAttributes: { "aria-label": "Chat message", enterkeyhint: "send" },
    });
    this.submit = submit;
    this.hitArea = new Rectangle(0, 0, INPUT_WIDTH, INPUT_HEIGHT);
  }

  private readonly submit: () => void;

  focus(): void {
    // Treat a Send press as part of editing, not an outside click that dismisses the keyboard.
    this.lastPressTime = performance.now();
    if (this.editing) {
      this.input?.focus();
    } else {
      this._startEditing();
    }
  }

  blur(): void {
    this.stopEditing();
  }

  setFontSize(fontSize: number): void {
    if (this.inputField) {
      this.inputField.style.fontSize = fontSize;
      if (this._cursor) this._cursor.height = this.inputField.height * 0.8;
    }
    if (this.placeholder) this.placeholder.style.fontSize = fontSize;
    this.padding = [fontSize > CHAT_FONT_SIZE ? 4 : 8, 8];
    this.updateInputMaskSize();
    this.align();
  }

  protected override onKeyDown(event: KeyboardEvent): void {
    // The stock Enter handler ends editing; blur and Escape must not send.
    if (event.key === "Enter" && !event.metaKey && !event.ctrlKey) {
      if (!this.composing && !event.isComposing && event.keyCode !== 229) {
        event.preventDefault();
        this.submit();
      }
    } else {
      super.onKeyDown(event);
    }
  }
}

export class ChatPanel extends Container {
  private readonly history = new ScrollBox({
    type: "vertical",
    width: HISTORY_WIDTH,
    height: HISTORY_HEIGHT,
    background: "#111827",
    radius: 6,
    elementsMargin: ROW_GAP,
    leftPadding: HISTORY_LEFT_PADDING,
    rightPadding: HISTORY_RIGHT_PADDING,
    disableEasing: true,
    globalScroll: false,
  });
  private readonly scrollbar = new Container({
    visible: false,
    x: HISTORY_WIDTH - SCROLLBAR_INSET - SCROLLBAR_WIDTH,
    y: SCROLLBAR_INSET,
  });
  private readonly scrollThumb = new Graphics({ eventMode: "static", cursor: "grab" });
  private scrollDrag: { pointerId: number; grabOffset: number } | undefined;
  private readonly input = new ChatInput(() => void this.submit());
  private readonly sendButton = new FancyButton({
    defaultView: new Graphics().roundRect(0, 0, 72, INPUT_HEIGHT, 6).fill("#2563eb"),
    hoverView: new Graphics().roundRect(0, 0, 72, INPUT_HEIGHT, 6).fill("#3b82f6"),
    pressedView: new Graphics().roundRect(0, 0, 72, INPUT_HEIGHT, 6).fill("#1d4ed8"),
    disabledView: new Graphics().roundRect(0, 0, 72, INPUT_HEIGHT, 6).fill("#4b5563"),
    text: new Text({ text: "Send", style: { fontFamily: "system-ui", fontSize: CHAT_FONT_SIZE, fill: "#ffffff" } }),
    anchor: 0.5,
    x: 336,
    y: 218,
  });
  private readonly status = new Text({
    text: "No system notifications received.",
    style: {
      fontFamily: "system-ui", fontSize: STATUS_FONT_SIZE, fill: "#d1d5db",
      wordWrap: true, breakWords: true, wordWrapWidth: HISTORY_WIDTH,
    },
  });
  private readonly send: (message: string) => Promise<void>;
  private notification = "No system notifications received.";
  private error: string | undefined;
  private connected = false;
  private sending = false;
  private fontScale = 1;

  constructor(send: (message: string) => Promise<void>) {
    super();
    this.send = send;
    this.label = "Global chat";
    this.visible = false;
    this.history.position.set(PADDING, PADDING);
    this.history.addChild(this.scrollbar);
    this.scrollbar.addChild(
      new Graphics().roundRect(0, 0, SCROLLBAR_WIDTH, SCROLLBAR_HEIGHT, 4).fill("#334155"),
      this.scrollThumb,
    );
    this.history.onScroll.connect(() => this.syncScrollThumb());
    this.scrollThumb.on("pointerdown", event => {
      if (event.button !== 0 || this.scrollDrag !== undefined) return;
      event.stopPropagation();
      this.scrollDrag = {
        pointerId: event.pointerId,
        grabOffset: event.getLocalPosition(this.scrollThumb).y,
      };
    });
    this.scrollThumb.on("globalpointermove", event => {
      const drag = this.scrollDrag;
      if (drag?.pointerId !== event.pointerId) return;
      const travel = SCROLLBAR_HEIGHT - this.scrollThumb.height;
      if (travel <= 0) return;
      const thumbY = event.getLocalPosition(this.scrollbar).y - drag.grabOffset;
      const progress = Math.min(1, Math.max(0, thumbY / travel));
      this.history.scrollToPosition({ y: progress * this.historyScrollRange });
      this.syncScrollThumb();
    });
    const releaseThumb = (event: FederatedPointerEvent): void => {
      if (this.scrollDrag?.pointerId === event.pointerId) this.scrollDrag = undefined;
    };
    this.scrollThumb.on("pointerup", releaseThumb)
      .on("pointerupoutside", releaseThumb)
      .on("pointercancel", releaseThumb);
    this.input.position.set(PADDING, 200);
    this.status.position.set(PADDING, 244);
    this.sendButton.enabled = false;
    this.sendButton.onPress.connect(() => {
      this.input.focus();
      void this.submit();
    });
    this.addChild(
      new Graphics().roundRect(0, 0, PANEL_WIDTH, PANEL_HEIGHT, 8).fill("#1f2937").stroke("#4b5563"),
      this.history, this.input, this.sendButton, this.status,
    );
  }

  layout(screenWidth: number, screenHeight: number): void {
    const scale = Math.max(0, Math.min(1, (screenWidth - 2 * PADDING) / PANEL_WIDTH,
      (screenHeight - 2 * PADDING) / PANEL_HEIGHT));
    this.scale.set(scale);
    this.position.set(PADDING, screenHeight - PADDING - PANEL_HEIGHT * scale);
  }

  setConnectionState(state: ServerConnectionState): void {
    this.connected = state === "connected";
    this.visible = this.connected || state === "reconnecting";
    if (!this.visible) this.endEditing();
    this.sendButton.enabled = this.connected && !this.sending;
  }

  endEditing(): void {
    this.input.blur();
    this.scrollDrag = undefined;
  }

  setTextSize(size: ChatTextSize): void {
    this.fontScale = size === ChatTextSize.Large ? 1.5 : 1;
    const fontSize = CHAT_FONT_SIZE * this.fontScale;
    this.input.setFontSize(fontSize);
    if (this.sendButton.textView) this.sendButton.textView.style.fontSize = fontSize;
    this.status.style.fontSize = STATUS_FONT_SIZE * this.fontScale;

    const scrollOffset = -this.history.scrollY;
    const followLatest = scrollOffset >= this.historyScrollRange - 1;
    const topItem = this.history.items.findLast(item => item.y <= scrollOffset);
    const offsetFromItem = topItem === undefined ? 0 : scrollOffset - topItem.y;
    for (const item of this.history.items) {
      if (item instanceof Text) item.style.fontSize = fontSize;
    }
    this.history.list?.arrangeChildren();
    this.history.resize(true);
    const offset = followLatest ? this.historyScrollRange : (topItem?.y ?? 0) + offsetFromItem;
    this.history.scrollToPosition({ y: Math.min(this.historyScrollRange, offset) });
    this.updateScrollbar();
  }

  setNotification(message: string): void {
    this.notification = message;
    this.updateStatus();
  }

  addMessage({ sender, message, severity }: ChatMessage): void {
    let scrollY = this.history.scrollY;
    const followLatest = scrollY <= -this.historyScrollRange + 1;
    const oldest = this.history.items.length === HISTORY_LIMIT ? this.history.items[0] : undefined;
    if (oldest !== undefined) {
      scrollY += oldest.height + ROW_GAP;
      this.history.removeItem(0);
      oldest.destroy();
    }
    this.history.addItem(new Text({
      text: `${sender ?? "Server"}: ${message}`,
      style: {
        fontFamily: "system-ui", fontSize: CHAT_FONT_SIZE * this.fontScale,
        fill: sender === null && severity === "important" ? "#f87171" : "#f9fafb",
        wordWrap: true, breakWords: true, wordWrapWidth: HISTORY_WIDTH - HISTORY_LEFT_PADDING - HISTORY_RIGHT_PADDING,
      },
    }));
    const bottom = -this.historyScrollRange;
    this.history.scrollToPosition({ y: -(followLatest ? bottom : Math.min(0, Math.max(bottom, scrollY))) });
    this.updateScrollbar();
  }

  private get historyScrollRange(): number {
    return Math.max(0, this.history.scrollHeight - HISTORY_HEIGHT);
  }

  private updateScrollbar(): void {
    this.scrollbar.visible = this.historyScrollRange > 0;
    if (!this.scrollbar.visible) {
      this.scrollDrag = undefined;
      return;
    }
    const proportionalHeight = Math.round(SCROLLBAR_HEIGHT * HISTORY_HEIGHT / this.history.scrollHeight);
    const height = Math.min(SCROLLBAR_HEIGHT - 1, Math.max(MIN_THUMB_HEIGHT, proportionalHeight));
    this.scrollThumb.clear().roundRect(0, 0, SCROLLBAR_WIDTH, height, 4).fill("#94a3b8");
    this.syncScrollThumb();
  }

  private syncScrollThumb(): void {
    if (!this.scrollbar.visible) return;
    const progress = Math.min(1, Math.max(0, -this.history.scrollY / this.historyScrollRange));
    this.scrollThumb.y = Math.round(progress * (SCROLLBAR_HEIGHT - this.scrollThumb.height));
  }

  private updateStatus(): void {
    this.status.text = this.error ?? this.notification;
    this.status.style.fill = this.error === undefined ? "#d1d5db" : "#fca5a5";
  }

  private async submit(): Promise<void> {
    const message = this.input.value;
    if (!this.connected || this.sending || message.trim().length === 0) return;

    this.sending = true;
    this.sendButton.enabled = false;
    this.error = undefined;
    this.updateStatus();
    try {
      await this.send(message);
      if (this.input.value === message) this.input.value = "";
    } catch (error) {
      this.error = error instanceof Error ? error.message : "Could not send the chat message.";
      this.updateStatus();
      console.warn("Could not send the chat message.", error);
    } finally {
      this.sending = false;
      this.sendButton.enabled = this.connected;
    }
  }
}
