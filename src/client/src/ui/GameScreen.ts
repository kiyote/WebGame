import { Application, Container } from "pixi.js";
import type { Ticker } from "pixi.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";
import { ServerStatusComponent } from "./ServerStatusComponent.js";
import { UIScreen } from "./UIScreen.js";

export class GameScreen {
  readonly gameLayer = new Container();
  readonly uiLayer = new Container();
  readonly uiScreen: UIScreen;
  private readonly app: Application;
  private readonly serverStatus = new ServerStatusComponent();

  private constructor(app: Application, uiScreen: UIScreen) {
    this.app = app;
    this.uiScreen = uiScreen;
    this.gameLayer.label = "Game components";
    this.uiLayer.label = "UI components";
    this.uiLayer.addChild(this.uiScreen, this.serverStatus);
    this.app.stage.addChild(this.gameLayer, this.uiLayer);
    this.app.renderer.on("resize", this.layout);
    this.app.ticker.add(this.update);
    this.layout();
  }

  static async create(host: HTMLElement, uiScreen: UIScreen): Promise<GameScreen> {
    const app = new Application();

    await app.init({
      background: "#111827",
      resizeTo: host,
      antialias: true,
      autoDensity: true,
      resolution: window.devicePixelRatio,
    });

    app.canvas.setAttribute("aria-label", "WebGame.Client");
    app.canvas.setAttribute("aria-description", "Not connected to WebGame.Server.");
    host.appendChild(app.canvas);

    return new GameScreen(app, uiScreen);
  }

  setConnectionState(state: ServerConnectionState): void {
    this.serverStatus.setConnectionState(state);
    this.app.canvas.setAttribute("aria-description", this.serverStatus.description);
  }

  setAveragePing(milliseconds: number): void {
    this.serverStatus.setAveragePing(milliseconds);
    this.app.canvas.setAttribute("aria-description", this.serverStatus.description);
  }

  private readonly layout = (): void => {
    this.uiScreen.layout(this.app.screen.width, this.app.screen.height);
    this.serverStatus.layout(this.app.screen.width);
  };

  private readonly update = (ticker: Ticker): void => {
    this.uiScreen.update(ticker);
  };
}
