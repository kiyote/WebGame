import { ServerConnection } from "./network/ServerConnection.js";
import { GameScreen } from "./ui/GameScreen.js";
import { ScreenTitle } from "./ui/ScreenTitle.js";
import { ServerStatusComponent } from "./ui/ServerStatusComponent.js";
import { SystemNotificationComponent } from "./ui/SystemNotificationComponent.js";
import { UIScreen } from "./ui/UIScreen.js";

const game = document.querySelector<HTMLElement>("#game");

try {
  if (game === null) {
    throw new Error("The game container is missing.");
  }

  const uiScreen = new UIScreen();
  const serverStatusComponent = new ServerStatusComponent();
  const systemNotificationComponent = new SystemNotificationComponent();
  uiScreen.attach(new ScreenTitle());
  uiScreen.attach(serverStatusComponent);
  uiScreen.attach(systemNotificationComponent);
  await GameScreen.create(game, uiScreen);
  const connection = new ServerConnection({
    onStateChanged: (state) => serverStatusComponent.setConnectionState(state),
    onNotificationChanged: (message) => systemNotificationComponent.setSystemNotification(message),
  });

  serverStatusComponent.setServerStatus("Not connected to WebGame.Server.");
  systemNotificationComponent.setSystemNotification("No system notifications received.");
  serverStatusComponent.setConnectHandler(() => void connection.connect());
} catch (error) {
  console.error("Could not initialize WebGame.Client.", error);
}
