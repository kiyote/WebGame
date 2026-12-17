import { FancyButton, ScrollBox } from "@pixi/ui";
import { Container, Graphics, Text } from "pixi.js";
import type { FederatedPointerEvent } from "pixi.js";
import type { ChatMessage } from "../network/ChatMessage.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";
import { ChatInput } from "./ChatInput.js";
import { ChatTextSize, ChatWindowSize } from "./ClientOptions.js";

const NO_NOTIFICATIONS = "No system notifications received.";
const PANEL_WIDTH = 384;
const PANEL_HEIGHT = 284;
const PADDING = 12;
const TOGGLE_WIDTH = 32;
const TOGGLE_HEIGHT = 24;
const STATUS_Y = 244;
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

export class ChatPanel extends Container {
  private readonly background = new Graphics();
  private panelWidth = PANEL_WIDTH;
  private collapsed = false;
  private readonly toggleIcon = new Graphics().moveTo(-5, -3).lineTo(0, 3).lineTo(5, -3)
    .stroke({ color: "#f9fafb", width: 2, cap: "round", join: "round" });
  private readonly toggle = new FancyButton({
    label: "Collapse chat",
    anchor: 0.5,
    defaultView: new Graphics().roundRect(0, 0, TOGGLE_WIDTH, TOGGLE_HEIGHT, 6).fill("#334155"),
    hoverView: new Graphics().roundRect(0, 0, TOGGLE_WIDTH, TOGGLE_HEIGHT, 6).fill("#475569"),
    pressedView: new Graphics().roundRect(0, 0, TOGGLE_WIDTH, TOGGLE_HEIGHT, 6).fill("#1e293b"),
    icon: this.toggleIcon,
    defaultIconAnchor: 0,
    x: TOGGLE_WIDTH / 2,
  });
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
  private readonly input = new ChatInput(() => void this.submit(), INPUT_WIDTH, INPUT_HEIGHT, CHAT_FONT_SIZE);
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
    text: NO_NOTIFICATIONS,
    style: {
      fontFamily: "system-ui", fontSize: STATUS_FONT_SIZE, fill: "#d1d5db",
      wordWrap: true, breakWords: true, wordWrapWidth: HISTORY_WIDTH,
    },
  });
  private readonly send: (message: string) => Promise<void>;
  private rows = new Map<string, { message: ChatMessage; view: Text }>();
  private notification = NO_NOTIFICATIONS;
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
    this.status.x = PADDING;
    this.sendButton.enabled = false;
    this.sendButton.onPress.connect(() => {
      this.input.focus();
      void this.submit();
    });
    this.toggle.onPress.connect(() => this.toggleCollapsed());
    this.drawBackground();
    this.addChild(
      this.toggle, this.background,
      this.history, this.input, this.sendButton, this.status,
    );
  }

  layout(screenWidth: number, screenHeight: number): void {
    const scale = Math.max(0, Math.min(1, (screenWidth - 2 * PADDING) / this.panelWidth,
      (screenHeight - 2 * PADDING) / (PANEL_HEIGHT + TOGGLE_HEIGHT)));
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

  setWindowSize(size: ChatWindowSize): void {
    const width = size === ChatWindowSize.Wide ? PANEL_WIDTH * 1.5 : PANEL_WIDTH;
    if (width === this.panelWidth) return;
    this.panelWidth = width;
    const extraWidth = width - PANEL_WIDTH;
    const historyWidth = width - 2 * PADDING;
    this.input.setInputWidth(INPUT_WIDTH + extraWidth);
    this.sendButton.x = 336 + extraWidth;
    this.scrollbar.x = historyWidth - SCROLLBAR_INSET - SCROLLBAR_WIDTH;
    this.status.style.wordWrapWidth = historyWidth;
    this.drawBackground();
    this.reflowHistory(item => {
      item.style.wordWrapWidth = historyWidth - HISTORY_LEFT_PADDING - HISTORY_RIGHT_PADDING;
    }, historyWidth);
  }

  setTextSize(size: ChatTextSize): void {
    this.fontScale = size === ChatTextSize.Large ? 1.5 : 1;
    const fontSize = CHAT_FONT_SIZE * this.fontScale;
    this.input.setFontSize(fontSize);
    if (this.sendButton.textView) this.sendButton.textView.style.fontSize = fontSize;
    this.status.style.fontSize = STATUS_FONT_SIZE * this.fontScale;
    if (this.collapsed) this.drawBackground();

    this.reflowHistory(item => { item.style.fontSize = fontSize; });
  }

  setNotification(message: string | undefined): void {
    this.notification = message ?? NO_NOTIFICATIONS;
    this.updateStatus();
    if (this.collapsed) this.drawBackground();
  }

  setMessages(messages: readonly ChatMessage[]): void {
    const ids = [...this.rows.keys()];
    const unchanged = (message: ChatMessage, previous?: ChatMessage): boolean =>
      previous?.message === message.message && previous.sender === message.sender && previous.severity === message.severity;
    if (ids.length === messages.length &&
      messages.every((message, index) => ids[index] === message.id && unchanged(message, this.rows.get(message.id)?.message))) return;

    const offset = -this.history.scrollY;
    const followLatest = offset >= this.historyScrollRange - 1;
    const topIndex = this.history.items.findLastIndex(item => item.y <= offset);
    const topId = ids[topIndex];
    const topItem = this.history.items[topIndex];
    const offsetFromItem = topItem === undefined ? 0 : offset - topItem.y;
    const next = new Map<string, { message: ChatMessage; view: Text }>();
    for (const message of messages) {
      const current = this.rows.get(message.id);
      next.set(message.id, current && unchanged(message, current.message)
        ? current : { message, view: this.createMessageRow(message) });
    }
    this.history.removeItems();
    for (const [id, row] of this.rows) {
      if (next.get(id) !== row) row.view.destroy();
    }
    this.rows = next;
    this.history.addItems([...next.values()].map(row => row.view));
    const topRow = topId === undefined ? undefined : next.get(topId)?.view;
    const anchor = topRow === undefined ? 0 : topRow.y + offsetFromItem;
    this.history.scrollToPosition({ y: followLatest ? this.historyScrollRange : Math.min(this.historyScrollRange, anchor) });
    this.updateScrollbar();
  }

  private createMessageRow({ sender, message, severity }: ChatMessage): Text {
    return new Text({
      text: `${sender ?? "Server"}: ${message}`,
      style: {
        fontFamily: "system-ui", fontSize: CHAT_FONT_SIZE * this.fontScale,
        fill: sender === null && severity === "important" ? "#f87171" : "#f9fafb",
        wordWrap: true, breakWords: true, wordWrapWidth: this.history.width - HISTORY_LEFT_PADDING - HISTORY_RIGHT_PADDING,
      },
    });
  }

  private toggleCollapsed(): void {
    this.collapsed = !this.collapsed;
    if (this.collapsed) this.endEditing();
    this.history.visible = this.input.visible = this.sendButton.visible = !this.collapsed;
    this.toggleIcon.rotation = this.collapsed ? Math.PI : 0;
    this.toggle.label = this.collapsed ? "Expand chat" : "Collapse chat";
    this.updateStatus();
    this.drawBackground();
  }

  private drawBackground(): void {
    const height = this.collapsed
      ? Math.max(PANEL_HEIGHT - STATUS_Y + PADDING, Math.ceil(this.status.height) + 2 * PADDING)
      : PANEL_HEIGHT;
    const top = PANEL_HEIGHT - height;
    this.toggle.y = top - TOGGLE_HEIGHT / 2;
    this.status.y = this.collapsed ? top + PADDING : STATUS_Y;
    this.background.clear().roundRect(0, top, this.panelWidth, height, 8).fill("#1f2937").stroke("#4b5563");
  }

  private reflowHistory(updateItem: (item: Text) => void, width = this.history.width): void {
    const scrollOffset = -this.history.scrollY;
    const followLatest = scrollOffset >= this.historyScrollRange - 1;
    const topItem = this.history.items.findLast(item => item.y <= scrollOffset);
    const offsetFromItem = topItem === undefined ? 0 : scrollOffset - topItem.y;
    for (const item of this.history.items) {
      if (item instanceof Text) updateItem(item);
    }
    this.history.list?.arrangeChildren();
    if (width === this.history.width) this.history.resize(true);
    else this.history.width = width;
    const offset = followLatest ? this.historyScrollRange : (topItem?.y ?? 0) + offsetFromItem;
    this.history.scrollToPosition({ y: Math.min(this.historyScrollRange, offset) });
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
    const error = this.collapsed ? undefined : this.error;
    this.status.text = error ?? this.notification;
    this.status.style.fill = error === undefined ? "#d1d5db" : "#fca5a5";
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
