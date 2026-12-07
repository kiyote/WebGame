import { Container, Graphics, Rectangle, Text } from "pixi.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";

const STATUS_TEXT: Record<ServerConnectionState, string> = {
  connecting: "Connecting to WebGame.Server...",
  connected: "Connected to WebGame.Server.",
  reconnecting: "Reconnecting to WebGame.Server...",
  disconnected: "Disconnected from WebGame.Server.",
  failed: "Unable to connect to WebGame.Server.",
};

export class ServerStatusComponent extends Container {
  private state: ServerConnectionState | undefined;
  private averagePing: number | undefined;
  private readonly tooltip = new Container({ visible: false, eventMode: "none", y: 18 });
  private readonly tooltipBackground = new Graphics();
  private readonly tooltipText = new Text({
    x: 8,
    y: 5,
    style: { fontFamily: "system-ui", fontSize: 14, fill: "#f9fafb" },
  });
  private readonly dot = new Graphics().circle(0, 0, 8).fill("#ffffff");
  private readonly unplugged = new Graphics()
    .moveTo(-12, 0).lineTo(-8, 0)
    .roundRect(-8, -4, 5, 8, 2)
    .roundRect(4, -4, 5, 8, 2)
    .moveTo(1, -2).lineTo(4, -2)
    .moveTo(1, 2).lineTo(4, 2)
    .moveTo(9, 0).lineTo(12, 0)
    .stroke({ color: "#f9fafb", width: 2, cap: "round" });

  constructor() {
    super({ label: "Server status" });
    this.eventMode = "static";
    this.hitArea = new Rectangle(-16, -16, 32, 32);
    this.tooltip.addChild(this.tooltipBackground, this.tooltipText);
    this.addChild(this.dot, this.unplugged, this.tooltip);
    this.dot.tint = "#f87171";
    this.unplugged.visible = false;
    this.on("pointerenter", () => {
      this.tooltip.visible = true;
      this.updateTooltip();
    });
    this.on("pointerleave", () => {
      this.tooltip.visible = false;
    });
  }

  layout(screenWidth: number): void {
    this.position.set(screenWidth - 72, 32);
  }

  setConnectionState(state: ServerConnectionState): void {
    this.state = state;
    this.averagePing = undefined;
    this.dot.tint = state === "connected" ? "#4ade80" : "#f87171";
    this.dot.visible = state !== "reconnecting";
    this.unplugged.visible = state === "reconnecting";
    this.updateTooltip();
  }

  setAveragePing(milliseconds: number): void {
    this.averagePing = milliseconds;
    this.updateTooltip();
  }

  get description(): string {
    const status = this.state === undefined ? "Not connected to WebGame.Server." : STATUS_TEXT[this.state];
    return this.averagePing === undefined ? status : `${status} ${this.pingText}`;
  }

  private get pingText(): string {
    if (this.averagePing !== undefined) {
      return `Average ping: ${Math.round(this.averagePing)} ms`
    };
    return this.state === "connected" ? "Measuring ping..." : "Ping unavailable";
  }

  private updateTooltip(): void {
    if (!this.tooltip.visible) return;
    this.tooltipText.text = this.pingText;
    const width = Math.ceil(this.tooltipText.width) + 16;
    const height = Math.ceil(this.tooltipText.height) + 10;
    this.tooltip.x = 16 - width;
    this.tooltipBackground.clear().roundRect(0, 0, width, height, 5)
      .fill("#334155");
  }
}
