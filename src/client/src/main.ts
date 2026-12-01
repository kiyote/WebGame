import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { FancyButton } from "@pixi/ui";
import { Application, Container, Graphics, Text } from "pixi.js";

const game = document.querySelector<HTMLElement>("#game");
const serverStatus = document.querySelector<HTMLParagraphElement>("#server-status");

if (game === null || serverStatus === null) {
  throw new Error("The game container or server status element is missing.");
}

try {
  const app = new Application();

  await app.init({
    background: "#111827",
    resizeTo: game,
    antialias: true,
    autoDensity: true,
    resolution: window.devicePixelRatio,
  });

  app.canvas.setAttribute("aria-label", "WebGame.Client");
  game.appendChild(app.canvas);

  const scene = new Container();
  const title = new Text({
    text: "WebGame.Client",
    anchor: { x: 0.5, y: 0 },
    x: 180,
    style: { fontFamily: "system-ui", fontSize: 32, fill: "#f9fafb" },
  });
  const status = new Text({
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
  const connectButton = new FancyButton({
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

  scene.addChild(title, status, connectButton);
  app.stage.addChild(scene);

  function layout(): void {
    const scale = Math.max(0, Math.min(1, (app.screen.width - 32) / 360, (app.screen.height - 32) / 208));

    scene.scale.set(scale);
    scene.position.set((app.screen.width - 360 * scale) / 2, (app.screen.height - 208 * scale) / 2);
  }

  app.renderer.on("resize", layout);
  layout();

  const connection = new HubConnectionBuilder()
    .withUrl("/hubs/game")
    .configureLogging(LogLevel.Warning)
    .build();

  const updateStatus = (message: string): void => {
    status.text = message;
    serverStatus.textContent = message;
  };

  connection.onclose((error?: Error) => {
    updateStatus("Disconnected from WebGame.Server.");
    connectButton.text = "Reconnect";
    connectButton.enabled = true;

    if (error !== undefined) {
      console.error("The SignalR connection was lost.", error);
    }
  });

  const connect = async (): Promise<void> => {
    connectButton.enabled = false;
    connectButton.text = "Connecting...";
    updateStatus("Connecting to WebGame.Server...");

    try {
      await connection.start();

      if (connection.state === HubConnectionState.Connected) {
        updateStatus("Connected to WebGame.Server.");
        connectButton.text = "Connected";
      }
    } catch (error) {
      updateStatus("Unable to connect to WebGame.Server.");
      connectButton.text = "Reconnect";
      console.error("Could not establish the SignalR connection.", error);
    } finally {
      connectButton.enabled = connection.state === HubConnectionState.Disconnected;
    }
  };

  updateStatus(status.text);
  serverStatus.classList.add("visually-hidden");
  connectButton.onPress.connect(() => void connect());
} catch (error) {
  serverStatus.classList.remove("visually-hidden");
  serverStatus.textContent = "Unable to initialize the game renderer. Check the browser console for details.";
  console.error("Could not initialize WebGame.Client.", error);
}
