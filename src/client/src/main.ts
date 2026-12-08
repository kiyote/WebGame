import { ServerConnection } from "./network/ServerConnection.js";
import { ChatPanel } from "./ui/ChatPanel.js";
import { ClientOptions } from "./ui/ClientOptions.js";
import { GameScreen } from "./ui/GameScreen.js";
import { UIScreen } from "./ui/UIScreen.js";

const game = document.querySelector<HTMLElement>("#game");
const connectionScreen = document.querySelector<HTMLElement>("#connection-screen");
const connectionStatus = connectionScreen?.querySelector<HTMLElement>('[role="status"]');
const reconnectButton = connectionScreen?.querySelector("button");

try {
  if (game === null) {
    throw new Error("The game container is missing.");
  }
  if (!connectionScreen || !connectionStatus || !reconnectButton) {
    throw new Error("The connection screen is missing required markup.");
  }

  const uiScreen = new UIScreen();
  const chat = new ChatPanel(message => connection.sendChatMessage(message));
  const options = new ClientOptions();
  const gameScreen = await GameScreen.create(game, uiScreen, chat, options);
  const connection = new ServerConnection({
    onStateChanged: (state) => {
      gameScreen.setConnectionState(state);
      chat.setConnectionState(state);
      connectionScreen.hidden = state === "connected" || state === "reconnecting";
      connectionScreen.toggleAttribute("data-connecting", state === "connecting");
      reconnectButton.hidden = state !== "failed" && state !== "disconnected";
      if (!connectionScreen.hidden) {
        connectionStatus.textContent = state === "connecting" ? "Connecting..." :
          state === "failed" ? "Unable to connect to the server." : "Disconnected from the server.";
      }
    },
    onNotificationChanged: (message) => chat.setNotification(message),
    onChatMessage: (payload) => chat.addMessage(payload),
    onAveragePingChanged: (milliseconds) => gameScreen.setAveragePing(milliseconds),
  });
  reconnectButton.addEventListener("click", () => void connection.connect());
  await connection.connect();
} catch (error) {
  connectionScreen?.removeAttribute("data-connecting");
  if (connectionStatus) connectionStatus.textContent = "Could not initialize the game.";
  console.error("Could not initialize WebGame.Client.", error);
}
