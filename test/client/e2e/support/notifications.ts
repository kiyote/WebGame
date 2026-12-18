import type { Page, WebSocketRoute } from "@playwright/test";

export async function routeNotifications(page: Page): Promise<{
  send: (kind: "chat" | "notification", payload: object) => void;
  appendChat: (payloads: readonly object[]) => void;
  setPlayers: (payloads: readonly object[]) => void;
  setBlueprint: (data: object) => void;
  updateLastChat: (message: string) => void;
  clear: () => void;
  sendEvent: (target: string, ...args: unknown[]) => void;
}> {
  let socket: WebSocketRoute | undefined;
  let invocationId: string | undefined;
  let sequence = 0;
  let chat: object[] = [];
  const scene = new Map<string, { id: string; kind: string; data: unknown }>();
  await page.routeWebSocket("**/hubs/app?**", client => {
    socket = client;
    invocationId = undefined;
    scene.clear();
    chat = [];
    const server = client.connectToServer();
    client.onMessage(message => {
      if (typeof message === "string") {
        for (const frame of message.split("\u001e").filter(Boolean)) {
          const value = JSON.parse(frame);
          if (value.type === 4 && value.target === "WatchScene") {
            invocationId = value.invocationId;
          }
        }
      }
      server.send(message);
    });
    server.onMessage(message => {
      if (typeof message !== "string") {
        client.send(message);
        return;
      }
      const frames = message.split("\u001e").filter(frame => frame && JSON.parse(frame).type !== 2);
      if (frames.length > 0) client.send(frames.join("\u001e") + "\u001e");
    });
  });

  const send = (frame: object): void => {
    if (socket === undefined) throw new Error("SignalR did not establish a WebSocket connection.");
    socket.send(JSON.stringify(frame) + "\u001e");
  };
  const sendScene = (): void => {
    if (invocationId === undefined) throw new Error("SignalR did not start the scene stream.");
    send({ type: 2, invocationId, item: [...scene.values()] });
  };
  const sendChat = (): void => {
    scene.set("chat", { id: "chat", kind: "chat", data: chat });
    sendScene();
  };
  const appendChat = (payloads: readonly object[]): void => {
    chat = [...chat, ...payloads.map(payload => ({ ...payload, id: `${++sequence}` }))].slice(-200);
    sendChat();
  };
  return {
    send(kind, payload) {
      if (kind === "chat") {
        appendChat([payload]);
      } else {
        scene.set("test-notice", { id: "test-notice", kind: "notification", data: payload });
        sendScene();
      }
    },
    appendChat,
    setPlayers(payloads) {
      for (const [id, item] of scene) {
        if (item.kind === "player") scene.delete(id);
      }
      payloads.forEach((data, index) => {
        const id = `player:${index}`;
        scene.set(id, { id, kind: "player", data });
      });
      sendScene();
    },
    setBlueprint(data) {
      const id = "shipBlueprint:test";
      scene.set(id, { id, kind: "shipBlueprint", data });
      sendScene();
    },
    updateLastChat(message) {
      const last = chat.at(-1);
      if (last === undefined) throw new Error("No chat message to update.");
      chat = [...chat.slice(0, -1), { ...last, message }];
      sendChat();
    },
    clear() {
      scene.clear();
      chat = [];
      sendScene();
    },
    sendEvent(target, ...args) {
      send({ type: 1, target, arguments: args });
    },
  };
}
