import { FancyButton } from "@pixi/ui";
import { Container, Graphics, Text } from "pixi.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";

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

export class ServerStatusComponent extends Container {
  private readonly status: Text;
  private readonly connectButton: FancyButton;

  constructor() {
    super();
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

    this.addChild(this.status, this.connectButton);
  }

  setServerStatus(message: string): void {
    this.status.text = message;
  }

  setConnectionState(state: ServerConnectionState): void {
    const presentation = CONNECTION_PRESENTATION[state];
    this.setServerStatus(presentation.status);
    this.connectButton.text = presentation.buttonText;
    this.connectButton.enabled = presentation.buttonEnabled;
  }

  setConnectHandler(handler: () => void): void {
    this.connectButton.onPress.connect(handler);
  }
}
