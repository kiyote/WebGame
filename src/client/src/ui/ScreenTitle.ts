import { Container, Text } from "pixi.js";

export class ScreenTitle extends Container {
  constructor() {
    super();
    this.addChild(new Text({
      text: "WebGame.Client",
      anchor: { x: 0.5, y: 0 },
      x: 180,
      style: { fontFamily: "system-ui", fontSize: 32, fill: "#f9fafb" },
    }));
  }
}
