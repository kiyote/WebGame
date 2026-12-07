import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { isChatMessage } from "./ChatMessage.js";
import type { ServerConnectionCallbacks } from "./ServerConnectionCallbacks.js";
import type { ServerConnectionState } from "./ServerConnectionState.js";

const PING_INTERVAL_MS = 3000;
const PING_SAMPLE_COUNT = 5;

export class ServerConnection {
  private readonly connection = new HubConnectionBuilder()
    .withUrl("/hubs/app")
    .configureLogging(LogLevel.Warning)
    .withAutomaticReconnect()
    .build();
  private readonly callbacks: ServerConnectionCallbacks;
  private pingSession = 0;
  private pingTimer: number | undefined;

  constructor(callbacks: ServerConnectionCallbacks) {
    this.callbacks = callbacks;
    this.connection.on("ClientConnected", (message: string) => {
      this.callbacks.onNotificationChanged(message);
    });
    this.connection.on("ClientDisconnected", (message: string) => {
      this.callbacks.onNotificationChanged(message);
    });
    this.connection.on("SlowDown", (retryAfterMs: number) => {
      this.callbacks.onNotificationChanged(`Too many requests. Try again in ${retryAfterMs} ms.`);
    });
    this.connection.on("ChatMessage", (payload: unknown) => {
      if (isChatMessage(payload)) {
        this.callbacks.onChatMessage(payload);
      } else {
        console.warn("Received an invalid chat message from WebGame.Server.");
      }
    });
    this.connection.onreconnecting(() => {
      this.setState("reconnecting");
    });
    this.connection.onreconnected(() => {
      this.setState("connected");
    });
    this.connection.onclose((error?: Error) => {
      this.setState("disconnected");

      if (error !== undefined) {
        console.error("The SignalR connection was lost.", error);
      }
    });
  }

  async connect(): Promise<void> {
    this.setState("connecting");

    try {
      await this.connection.start();

      if (this.connection.state === HubConnectionState.Connected) {
        this.setState("connected");
      }
    } catch (error) {
      this.setState("failed");
      console.error("Could not establish the SignalR connection.", error);
    }
  }

  async sendChatMessage(message: string): Promise<void> {
    const reply = await this.connection.invoke<unknown>("SendChatMessage", message);
    if (typeof reply === "object" && reply !== null && "ok" in reply && reply.ok === false) {
      throw new Error("Too many requests. Try sending again shortly.");
    }
  }

  private setState(state: ServerConnectionState): void {
    window.clearTimeout(this.pingTimer);
    const session = ++this.pingSession;
    this.callbacks.onStateChanged(state);
    if (state === "connected") {
      void this.samplePing(session, []);
    }
  }

  private async samplePing(session: number, samples: number[]): Promise<void> {
    const started = performance.now();
    try {
      const reply = await this.connection.invoke<unknown>("Ping");
      if (session !== this.pingSession) return;
      if (reply === true) {
        samples.push(performance.now() - started);
        if (samples.length > PING_SAMPLE_COUNT) samples.shift();
        this.callbacks.onAveragePingChanged(samples.reduce((sum, sample) => sum + sample, 0) / samples.length);
      }
    } catch (error) {
      if (session !== this.pingSession) return;
      console.warn("Could not measure SignalR ping.", error);
    }
    this.pingTimer = window.setTimeout(() => void this.samplePing(session, samples), PING_INTERVAL_MS);
  }
}
