import { Application, Container } from "pixi.js";
import type { Ticker } from "pixi.js";
import { UIScreen } from "./UIScreen.js";

export class GameScreen {
  readonly gameLayer = new Container();
  readonly uiLayer = new Container();
  readonly uiScreen: UIScreen;
  private readonly app: Application;

  private constructor(app: Application, uiScreen: UIScreen) {
    this.app = app;
    this.uiScreen = uiScreen;
    this.gameLayer.label = "Game components";
    this.uiLayer.label = "UI components";
    this.uiLayer.addChild(this.uiScreen);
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
    host.appendChild(app.canvas);

    return new GameScreen(app, uiScreen);
  }

  private readonly layout = (): void => {
    this.uiScreen.layout(this.app.screen.width, this.app.screen.height);
  };

  private readonly update = (ticker: Ticker): void => {
    this.uiScreen.update(ticker);
  };
}
