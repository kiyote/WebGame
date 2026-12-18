import { Application, Assets, Container } from "pixi.js";
import type { Texture, Ticker } from "pixi.js";
import "pixi.js/events";
import type { Player } from "../network/Player.js";
import type { ServerConnectionState } from "../network/ServerConnectionState.js";
import type { ShipBlueprint } from "../network/ShipBlueprint.js";
import type { ChatPanel } from "./ChatPanel.js";
import { ChatTextSize } from "./ClientOptions.js";
import type { ClientOptions } from "./ClientOptions.js";
import { OptionsPanel } from "./OptionsPanel.js";
import { PlayerRoster } from "./PlayerRoster.js";
import { ServerStatusComponent } from "./ServerStatusComponent.js";
import { ShipBlueprintLayer } from "./ShipBlueprintLayer.js";
import { StarfieldLayer } from "./StarfieldLayer.js";
import { UIScreen } from "./UIScreen.js";

export class GameScreen {
  readonly starfieldLayer: StarfieldLayer;
  readonly gameLayer = new Container();
  readonly uiLayer = new Container();
  readonly uiScreen: UIScreen;
  private readonly app: Application;
  private readonly chat: ChatPanel;
  private readonly serverStatus = new ServerStatusComponent();
  private readonly optionsPanel: OptionsPanel;
  private readonly playerRoster: PlayerRoster;
  private readonly blueprintLayer: ShipBlueprintLayer;

  private constructor(
    host: HTMLElement, app: Application, starfieldLayer: StarfieldLayer, uiScreen: UIScreen, chat: ChatPanel, options: ClientOptions,
    blueprintLayer: ShipBlueprintLayer,
  ) {
    this.app = app;
    this.starfieldLayer = starfieldLayer;
    this.blueprintLayer = blueprintLayer;
    this.chat = chat;
    const textSize = options.getChatTextSize();
    if (textSize !== ChatTextSize.Default) chat.setTextSize(textSize);
    options.onChatTextSizeChanged(size => chat.setTextSize(size));
    chat.setWindowSize(options.getChatWindowSize());
    options.onChatWindowSizeChanged(size => {
      chat.setWindowSize(size);
      chat.layout(app.screen.width, app.screen.height);
    });
    this.playerRoster = new PlayerRoster(host, visible => this.serverStatus.setTooltipVisible(visible));
    this.optionsPanel = new OptionsPanel(options, open => {
      if (open) {
        chat.endEditing();
        this.serverStatus.setTooltipVisible(false);
      }
      this.playerRoster.setBlocked(open);
    });
    this.uiScreen = uiScreen;
    this.gameLayer.label = "Game components";
    this.gameLayer.addChild(this.blueprintLayer);
    this.uiLayer.label = "UI components";
    this.uiLayer.addChild(this.uiScreen, this.chat, this.serverStatus, this.optionsPanel);
    this.app.stage.addChild(this.starfieldLayer, this.gameLayer, this.uiLayer);
    this.app.renderer.on("resize", this.layout);
    this.app.ticker.add(this.update);
    this.layout();
  }

  static async create(host: HTMLElement, uiScreen: UIScreen, chat: ChatPanel, options: ClientOptions): Promise<GameScreen> {
    const [starTexture, blueprintLayer] = await Promise.all([
      Assets.load<Texture>("/images/star.svg"),
      ShipBlueprintLayer.create(),
    ]);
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

    return new GameScreen(host, app, new StarfieldLayer(starTexture), uiScreen, chat, options, blueprintLayer);
  }

  setConnectionState(state: ServerConnectionState): void {
    this.serverStatus.setConnectionState(state);
    this.playerRoster.setConnected(state === "connected");
    this.app.canvas.setAttribute("aria-description", this.serverStatus.description);
  }

  setAveragePing(milliseconds: number): void {
    this.serverStatus.setAveragePing(milliseconds);
    this.app.canvas.setAttribute("aria-description", this.serverStatus.description);
  }

  setPlayers(players: readonly Player[]): void {
    this.playerRoster.setPlayers(players);
  }

  setBlueprints(blueprints: ReadonlyMap<string, ShipBlueprint>): void {
    this.blueprintLayer.setBlueprints(blueprints);
  }

  private readonly layout = (): void => {
    this.starfieldLayer.layout(this.app.screen.width, this.app.screen.height);
    this.blueprintLayer.layout(this.app.screen.width, this.app.screen.height);
    this.uiScreen.layout(this.app.screen.width, this.app.screen.height);
    this.chat.layout(this.app.screen.width, this.app.screen.height);
    this.serverStatus.layout(this.app.screen.width);
    this.optionsPanel.layout(this.app.screen.width, this.app.screen.height);
  };

  private readonly update = (ticker: Ticker): void => {
    this.starfieldLayer.update(ticker);
    this.uiScreen.update(ticker);
  };
}
