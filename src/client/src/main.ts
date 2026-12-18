import { isChatMessage } from "./network/ChatMessage.js";
import { isPlayer } from "./network/Player.js";
import type { Player } from "./network/Player.js";
import { ServerConnection } from "./network/ServerConnection.js";
import { isShipBlueprint } from "./network/ShipBlueprint.js";
import type { ShipBlueprint } from "./network/ShipBlueprint.js";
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
  let lastNotification: string | undefined;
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
    onSceneChanged: scene => {
      const players: Player[] = [];
      const blueprints = new Map<string, ShipBlueprint>();
      for (const item of scene.values()) {
        if (item.kind === "player") {
          if (isPlayer(item.data)) players.push(item.data);
          else console.warn("Received an invalid player in the scene.");
        } else if (item.kind === "shipBlueprint") {
          if (isShipBlueprint(item.data)) blueprints.set(item.id, item.data);
          else console.warn("Received an invalid ship blueprint in the scene.");
        }
      }
      gameScreen.setPlayers(players);
      gameScreen.setBlueprints(blueprints);

      const notice = [...scene.values()].findLast(item => item.kind === "notification")?.data;
      const message = typeof notice === "object" && notice !== null && "message" in notice
        && typeof notice.message === "string" ? notice.message : undefined;
      if (notice !== undefined && message === undefined) console.warn("Received an invalid scene notification.");
      if (message !== lastNotification) {
        lastNotification = message;
        chat.setNotification(message);
      }

      const messages = scene.get("chat")?.data;
      if (messages === undefined) chat.setMessages([]);
      else if (Array.isArray(messages) && messages.every(isChatMessage)) chat.setMessages(messages);
      else console.warn("Received invalid scene chat history.");
    },
    onAveragePingChanged: (milliseconds) => gameScreen.setAveragePing(milliseconds),
  });
  reconnectButton.addEventListener("click", () => void connection.connect());
  await connection.connect();
} catch (error) {
  connectionScreen?.removeAttribute("data-connecting");
  if (connectionStatus) connectionStatus.textContent = "Could not initialize the game.";
  console.error("Could not initialize WebGame.Client.", error);
}
