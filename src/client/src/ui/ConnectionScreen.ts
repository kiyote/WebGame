import { Container } from "pixi.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";
import { ConnectButton } from "./ConnectButton.js";
import { ScreenTitle } from "./ScreenTitle.js";

export class ConnectionScreen extends Container {
  private readonly connectButton = new ConnectButton();

  constructor(connect: () => void) {
    super();
    this.addChild(new ScreenTitle(), this.connectButton);
    this.connectButton.setConnectHandler(connect);
  }

  setConnectionState(state: ServerConnectionState): void {
    this.visible = state !== "connected" && state !== "reconnecting";
    this.connectButton.setConnectionState(state);
  }
}
