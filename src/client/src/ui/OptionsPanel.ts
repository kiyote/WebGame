import { FancyButton } from "@pixi/ui";
import { Container, Graphics, Rectangle, Text } from "pixi.js";
import { ChatTextSize, ChatWindowSize } from "./ClientOptions.js";
import type { ClientOptions } from "./ClientOptions.js";

const PANEL_WIDTH = 360;
const PANEL_HEIGHT = 308;

function gearIcon(): Graphics {
  const outline: number[] = [];
  for (let tooth = 0; tooth < 8; tooth++) {
    for (const [offset, radius] of [[-0.5, 8], [-0.24, 11], [0.24, 11], [0.5, 8]] as const) {
      const angle = (tooth + offset) * Math.PI / 4;
      outline.push(Math.cos(angle) * radius, Math.sin(angle) * radius);
    }
  }
  return new Graphics().poly(outline).fill("#f9fafb").circle(0, 0, 3.5).cut();
}

function optionButton(label: string, x: number, y: number, width: number): FancyButton {
  const view = (color: string): Graphics => new Graphics().roundRect(0, 0, width, 36, 6).fill(color);
  return new FancyButton({
    x, y, anchor: 0.5,
    defaultView: view("#334155"),
    hoverView: view("#475569"),
    pressedView: view("#1e293b"),
    disabledView: view("#2563eb"),
    text: new Text({ text: label, style: { fontFamily: "system-ui", fontSize: 16, fill: "#f9fafb" } }),
  });
}

export class OptionsPanel extends Container {
  private readonly gear = new FancyButton({
    label: "Options",
    anchor: 0.5,
    defaultView: new Graphics().roundRect(0, 0, 32, 32, 6).fill("#334155"),
    hoverView: new Graphics().roundRect(0, 0, 32, 32, 6).fill("#475569"),
    pressedView: new Graphics().roundRect(0, 0, 32, 32, 6).fill("#1e293b"),
    icon: gearIcon(),
    defaultIconAnchor: 0, // The gear drawing is already centered on its local origin.
  });
  private readonly modal = new Container({ label: "Options modal", visible: false });
  private readonly backdrop = new Graphics({ eventMode: "static" });
  private readonly dialog = new Container();
  private readonly defaultSize = optionButton("Default", 110, 118, 124);
  private readonly largeSize = optionButton("Large", 250, 118, 124);
  private readonly defaultWindowSize = optionButton("Default", 110, 202, 124);
  private readonly wideWindowSize = optionButton("Wide", 250, 202, 124);
  private readonly onVisibilityChanged: (open: boolean) => void;

  constructor(options: ClientOptions, onVisibilityChanged: (open: boolean) => void) {
    super();
    this.onVisibilityChanged = onVisibilityChanged;
    this.gear.onPress.connect(() => {
      this.onVisibilityChanged(true);
      this.modal.visible = true;
      window.addEventListener("keydown", this.onKeyDown);
    });
    this.updateTextSizeSelection(options.getChatTextSize());
    options.onChatTextSizeChanged(size => this.updateTextSizeSelection(size));
    this.defaultSize.onPress.connect(() => options.setChatTextSize(ChatTextSize.Default));
    this.largeSize.onPress.connect(() => options.setChatTextSize(ChatTextSize.Large));
    this.updateWindowSizeSelection(options.getChatWindowSize());
    options.onChatWindowSizeChanged(size => this.updateWindowSizeSelection(size));
    this.defaultWindowSize.onPress.connect(() => options.setChatWindowSize(ChatWindowSize.Default));
    this.wideWindowSize.onPress.connect(() => options.setChatWindowSize(ChatWindowSize.Wide));

    const close = optionButton("Close", PANEL_WIDTH / 2, 266, 108);
    close.onPress.connect(() => this.close());
    const title = new Text({
      text: "Options", x: PANEL_WIDTH / 2, y: 24, anchor: { x: 0.5, y: 0 },
      style: { fontFamily: "system-ui", fontSize: 24, fill: "#f9fafb" },
    });
    const chatTextSize = new Text({
      text: "Chat Text Size", x: PANEL_WIDTH / 2, y: 72, anchor: { x: 0.5, y: 0 },
      style: { fontFamily: "system-ui", fontSize: 16, fill: "#f9fafb" },
    });
    const chatWindowSize = new Text({
      text: "Chat Window Size", x: PANEL_WIDTH / 2, y: 156, anchor: { x: 0.5, y: 0 },
      style: { fontFamily: "system-ui", fontSize: 16, fill: "#f9fafb" },
    });
    this.dialog.addChild(
      new Graphics().roundRect(0, 0, PANEL_WIDTH, PANEL_HEIGHT, 10).fill("#1f2937").stroke("#4b5563"),
      title, chatTextSize, this.defaultSize, this.largeSize,
      chatWindowSize, this.defaultWindowSize, this.wideWindowSize, close,
    );
    this.modal.addChild(this.backdrop, this.dialog);
    this.addChild(this.gear, this.modal);
  }

  layout(screenWidth: number, screenHeight: number): void {
    this.gear.position.set(screenWidth - 32, 32);
    this.backdrop.hitArea = new Rectangle(0, 0, screenWidth, screenHeight);
    this.backdrop.clear().rect(0, 0, screenWidth, screenHeight).fill({ color: "#000000", alpha: 0.6 });
    const scale = Math.max(0, Math.min(1, (screenWidth - 24) / PANEL_WIDTH, (screenHeight - 24) / PANEL_HEIGHT));
    this.dialog.scale.set(scale);
    this.dialog.position.set((screenWidth - PANEL_WIDTH * scale) / 2, (screenHeight - PANEL_HEIGHT * scale) / 2);
  }

  private readonly onKeyDown = (event: KeyboardEvent): void => {
    if (event.key === "Escape") {
      event.preventDefault();
      this.close();
    }
  };

  private updateTextSizeSelection(size: ChatTextSize): void {
    this.defaultSize.enabled = size !== ChatTextSize.Default;
    this.largeSize.enabled = size !== ChatTextSize.Large;
  }

  private updateWindowSizeSelection(size: ChatWindowSize): void {
    this.defaultWindowSize.enabled = size !== ChatWindowSize.Default;
    this.wideWindowSize.enabled = size !== ChatWindowSize.Wide;
  }

  private close(): void {
    this.modal.visible = false;
    this.onVisibilityChanged(false);
    window.removeEventListener("keydown", this.onKeyDown);
  }
}
