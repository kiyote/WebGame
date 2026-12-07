import { ServerConnection } from "./network/ServerConnection.js";
import { ConnectButton } from "./ui/ConnectButton.js";
import { GameScreen } from "./ui/GameScreen.js";
import { ScreenTitle } from "./ui/ScreenTitle.js";
import { SystemNotificationComponent } from "./ui/SystemNotificationComponent.js";
import { UIScreen } from "./ui/UIScreen.js";

const game = document.querySelector<HTMLElement>("#game");

try {
  if (game === null) {
    throw new Error("The game container is missing.");
  }

  const uiScreen = new UIScreen();
  const connectButton = new ConnectButton();
  const systemNotificationComponent = new SystemNotificationComponent();
  uiScreen.attach(new ScreenTitle());
  uiScreen.attach(connectButton);
  uiScreen.attach(systemNotificationComponent);
  const gameScreen = await GameScreen.create(game, uiScreen);
  const connection = new ServerConnection({
    onStateChanged: (state) => {
      gameScreen.setConnectionState(state);
      connectButton.setConnectionState(state);
    },
    onNotificationChanged: (message) => systemNotificationComponent.setSystemNotification(message),
    onAveragePingChanged: (milliseconds) => gameScreen.setAveragePing(milliseconds),
  });

  systemNotificationComponent.setSystemNotification("No system notifications received.");
  connectButton.setConnectHandler(() => void connection.connect());
} catch (error) {
  console.error("Could not initialize WebGame.Client.", error);
}
