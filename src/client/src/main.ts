import { GameScreen } from "./GameScreen.js";
import { ServerConnection } from "./ServerConnection.js";
import { UIScreen } from "./UIScreen.js";

const game = document.querySelector<HTMLElement>("#game");
const serverStatus = document.querySelector<HTMLParagraphElement>("#server-status");
const systemNotificationStatus = document.querySelector<HTMLParagraphElement>("#system-notification");

try {
  if (game === null || serverStatus === null || systemNotificationStatus === null) {
    throw new Error("The game container or a status element is missing.");
  }

  const uiScreen = new UIScreen(serverStatus, systemNotificationStatus);
  await GameScreen.create(game, uiScreen);
  const connection = new ServerConnection({
    onStateChanged: (state) => uiScreen.setConnectionState(state),
    onNotificationChanged: (message) => uiScreen.setSystemNotification(message),
  });

  serverStatus.classList.add("visually-hidden");
  uiScreen.setServerStatus("Not connected to WebGame.Server.");
  uiScreen.setSystemNotification("No system notifications received.");
  uiScreen.setConnectHandler(() => void connection.connect());
} catch (error) {
  if (serverStatus !== null) {
    serverStatus.classList.remove("visually-hidden");
    serverStatus.textContent = "Unable to initialize WebGame.Client. Check the browser console for details.";
  }
  console.error("Could not initialize WebGame.Client.", error);
}
