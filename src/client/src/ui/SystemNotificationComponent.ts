import { Container, Text } from "pixi.js";

export class SystemNotificationComponent extends Container {
  private readonly notification: Text;

  constructor() {
    super();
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

    this.addChild(this.notification);
  }

  setSystemNotification(message: string): void {
    this.notification.text = message;
  }
}
