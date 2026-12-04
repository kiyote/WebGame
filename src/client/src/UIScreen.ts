import { FancyButton } from "@pixi/ui";
import { Container, Graphics, Text } from "pixi.js";
import type { ServerConnectionState } from "./ServerConnection.js";

const SCREEN_WIDTH = 360;
const SCREEN_HEIGHT = 288;

const CONNECTION_PRESENTATION: Record<ServerConnectionState, { status: string; buttonText: string; buttonEnabled: boolean }> = {
  connecting: {
    status: "Connecting to WebGame.Server...",
    buttonText: "Connecting...",
    buttonEnabled: false,
  },
  connected: {
    status: "Connected to WebGame.Server.",
    buttonText: "Connected",
    buttonEnabled: false,
  },
  reconnecting: {
    status: "Reconnecting to WebGame.Server...",
    buttonText: "Reconnecting...",
    buttonEnabled: false,
  },
  disconnected: {
    status: "Disconnected from WebGame.Server.",
    buttonText: "Reconnect",
    buttonEnabled: true,
  },
  failed: {
    status: "Unable to connect to WebGame.Server.",
    buttonText: "Reconnect",
    buttonEnabled: true,
  },
};

export class UIScreen extends Container {
  private readonly status: Text;
  private readonly notification: Text;
  private readonly connectButton: FancyButton;
  private readonly serverStatusElement: HTMLParagraphElement;
  private readonly systemNotificationElement: HTMLParagraphElement;

  constructor(
    serverStatusElement: HTMLParagraphElement,
    systemNotificationElement: HTMLParagraphElement,
  ) {
    super();
    this.serverStatusElement = serverStatusElement;
    this.systemNotificationElement = systemNotificationElement;
    this.label = "UI screen";

    const title = new Text({
      text: "WebGame.Client",
      anchor: { x: 0.5, y: 0 },
      x: 180,
      style: { fontFamily: "system-ui", fontSize: 32, fill: "#f9fafb" },
    });
    this.status = new Text({
      text: "Not connected to WebGame.Server.",
      anchor: { x: 0.5, y: 0 },
      x: 180,
      y: 56,
      style: {
        fontFamily: "system-ui",
        fontSize: 18,
        fill: "#d1d5db",
        align: "center",
        wordWrap: true,
        wordWrapWidth: 328,
      },
    });
    this.connectButton = new FancyButton({
      defaultView: new Graphics().roundRect(0, 0, 240, 52, 10).fill("#2563eb"),
      hoverView: new Graphics().roundRect(0, 0, 240, 52, 10).fill("#3b82f6"),
      pressedView: new Graphics().roundRect(0, 0, 240, 52, 10).fill("#1d4ed8"),
      disabledView: new Graphics().roundRect(0, 0, 240, 52, 10).fill("#4b5563"),
      text: new Text({
        text: "Connect",
        style: { fontFamily: "system-ui", fontSize: 18, fill: "#ffffff" },
      }),
      anchor: 0.5,
      x: 180,
      y: 160,
    });
    this.notification = new Text({
      text: "No system notifications received.",
      anchor: { x: 0.5, y: 0 },
      x: 180,
      y: 208,
      style: {
        fontFamily: "system-ui",
        fontSize: 16,
        fill: "#d1d5db",
        align: "center",
        wordWrap: true,
        wordWrapWidth: 328,
      },
    });

    this.addChild(title, this.status, this.connectButton, this.notification);
  }

  setServerStatus(message: string): void {
    this.status.text = message;
    this.serverStatusElement.textContent = message;
  }

  setSystemNotification(message: string): void {
    this.notification.text = message;
    this.systemNotificationElement.textContent = message;
  }

  setConnectButton(text: string, enabled: boolean): void {
    this.connectButton.text = text;
    this.connectButton.enabled = enabled;
  }

  setConnectionState(state: ServerConnectionState): void {
    const presentation = CONNECTION_PRESENTATION[state];
    this.setServerStatus(presentation.status);
    this.setConnectButton(presentation.buttonText, presentation.buttonEnabled);
  }

  setConnectHandler(handler: () => void): void {
    this.connectButton.onPress.connect(handler);
  }

  setVisible(visible: boolean): void {
    this.visible = visible;
  }

  toggleVisibility(): void {
    this.visible = !this.visible;
  }

  layout(screenWidth: number, screenHeight: number): void {
    const scale = Math.max(0, Math.min(1, (screenWidth - 32) / SCREEN_WIDTH, (screenHeight - 32) / SCREEN_HEIGHT));

    this.scale.set(scale);
    this.position.set((screenWidth - SCREEN_WIDTH * scale) / 2, (screenHeight - SCREEN_HEIGHT * scale) / 2);
  }
}
