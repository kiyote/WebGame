import { ServerConnection } from "./network/ServerConnection.js";
import { ChatPanel } from "./ui/ChatPanel.js";
import { ClientOptions } from "./ui/ClientOptions.js";
import { ConnectionScreen } from "./ui/ConnectionScreen.js";
import { GameScreen } from "./ui/GameScreen.js";
import { UIScreen } from "./ui/UIScreen.js";

const game = document.querySelector<HTMLElement>("#game");

try {
  if (game === null) {
    throw new Error("The game container is missing.");
  }

  const uiScreen = new UIScreen();
  const connectionScreen = new ConnectionScreen(() => void connection.connect());
  uiScreen.attach(connectionScreen);
  const chat = new ChatPanel(message => connection.sendChatMessage(message));
  const options = new ClientOptions();
  const gameScreen = await GameScreen.create(game, uiScreen, chat, options);
  const connection = new ServerConnection({
    onStateChanged: (state) => {
      gameScreen.setConnectionState(state);
      connectionScreen.setConnectionState(state);
      chat.setConnectionState(state);
    },
    onNotificationChanged: (message) => chat.setNotification(message),
    onChatMessage: (payload) => chat.addMessage(payload),
    onAveragePingChanged: (milliseconds) => gameScreen.setAveragePing(milliseconds),
  });
} catch (error) {
  console.error("Could not initialize WebGame.Client.", error);
}
