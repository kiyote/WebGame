import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import type { ServerConnectionCallbacks } from "./ServerConnectionCallbacks.js";
import type { ServerConnectionState } from "./ServerConnectionState.js";

export class ServerConnection {
  private readonly connection = new HubConnectionBuilder()
    .withUrl("/hubs/app")
    .configureLogging(LogLevel.Warning)
    .withAutomaticReconnect()
    .build();
  private readonly callbacks: ServerConnectionCallbacks;

  constructor(callbacks: ServerConnectionCallbacks) {
    this.callbacks = callbacks;
    this.connection.on("ClientConnected", (connectionId: string, userName: string) => {
      this.callbacks.onNotificationChanged(`Client ${connectionId} connected as ${userName}.`);
    });
    this.connection.on("ClientDisconnected", (connectionId: string, userName: string) => {
      this.callbacks.onNotificationChanged(`Client ${connectionId} disconnected as ${userName}.`);
    });
    this.connection.on("SlowDown", (retryAfterMs: number) => {
      this.callbacks.onNotificationChanged(`Too many requests. Try again in ${retryAfterMs} ms.`);
    });
    this.connection.onreconnecting(() => {
      this.callbacks.onStateChanged("reconnecting");
    });
    this.connection.onreconnected(() => {
      this.callbacks.onStateChanged("connected");
    });
    this.connection.onclose((error?: Error) => {
      this.callbacks.onStateChanged("disconnected");

      if (error !== undefined) {
        console.error("The SignalR connection was lost.", error);
      }
    });
  }

  async connect(): Promise<void> {
    this.callbacks.onStateChanged("connecting");

    try {
      await this.connection.start();

      if (this.connection.state === HubConnectionState.Connected) {
        this.callbacks.onStateChanged("connected");
      }
    } catch (error) {
      this.callbacks.onStateChanged("failed");
      console.error("Could not establish the SignalR connection.", error);
    }
  }
}
