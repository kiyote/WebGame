import { FancyButton } from "@pixi/ui";
import { Container, Graphics, Text } from "pixi.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";

const BUTTON_PRESENTATION: Record<ServerConnectionState, { text: string; enabled: boolean }> = {
  connecting: {
    text: "Connecting...",
    enabled: false,
  },
  connected: {
    text: "Connected",
    enabled: false,
  },
  reconnecting: {
    text: "Reconnecting...",
    enabled: false,
  },
  disconnected: {
    text: "Reconnect",
    enabled: true,
  },
  failed: {
    text: "Reconnect",
    enabled: true,
  },
};

export class ConnectButton extends Container {
  private readonly connectButton: FancyButton;

  constructor() {
    super();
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

    this.addChild(this.connectButton);
  }

  setConnectionState(state: ServerConnectionState): void {
    const presentation = BUTTON_PRESENTATION[state];
    this.connectButton.text = presentation.text;
    this.connectButton.enabled = presentation.enabled;
  }

  setConnectHandler(handler: () => void): void {
    this.connectButton.onPress.connect(handler);
  }
}
