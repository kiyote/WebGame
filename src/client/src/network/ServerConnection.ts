import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import type { ISubscription } from "@microsoft/signalr";
import { isSceneObject } from "./SceneObject.js";
import type { SceneObject } from "./SceneObject.js";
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
  private sceneSubscription: ISubscription<unknown> | undefined;

  constructor(callbacks: ServerConnectionCallbacks) {
    this.callbacks = callbacks;
    this.connection.on("SlowDown", (retryAfterMs: number) => {
      this.callbacks.onNotificationChanged(`Too many requests. Try again in ${retryAfterMs} ms.`);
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
    this.sceneSubscription?.dispose();
    this.sceneSubscription = undefined;
    window.clearTimeout(this.pingTimer);
    const session = ++this.pingSession;
    this.callbacks.onStateChanged(state);
    if (state === "connected") {
      this.sceneSubscription = this.connection.stream<unknown>("WatchScene").subscribe({
        next: snapshot => this.applyScene(snapshot),
        complete: () => this.sceneStreamEnded(),
        error: error => this.sceneStreamEnded(error),
      });
      void this.samplePing(session, [], null);
    }
  }

  private applyScene(snapshot: unknown): void {
    if (!Array.isArray(snapshot)) {
      console.warn("Received an invalid scene snapshot from WebGame.Server.");
      return;
    }

    const scene = new Map<string, SceneObject>();
    const items: unknown[] = snapshot;
    for (const item of items) {
      if (!isSceneObject(item) || scene.has(item.id)) {
        console.warn("Received an invalid or duplicate object in a scene snapshot.");
        return;
      }
      scene.set(item.id, item);
    }
    this.callbacks.onSceneChanged(scene);
  }

  private sceneStreamEnded(error?: unknown): void {
    if (this.connection.state === HubConnectionState.Connected) {
      console.warn("The scene stream ended while connected.", error);
      this.callbacks.onNotificationChanged("Live notifications are unavailable.");
    }
  }

  private async samplePing(session: number, samples: number[], reportedPing: number | null): Promise<void> {
    const started = performance.now();
    try {
      const reply = await this.connection.invoke<unknown>("Ping", reportedPing);
      if (session !== this.pingSession) return;
      if (reply === true) {
        samples.push(performance.now() - started);
        if (samples.length > PING_SAMPLE_COUNT) samples.shift();
        const average = samples.reduce((sum, sample) => sum + sample, 0) / samples.length;
        reportedPing = average <= 60_000 ? Math.round(average) : null;
        this.callbacks.onAveragePingChanged(average);
      }
    } catch (error) {
      if (session !== this.pingSession) return;
      console.warn("Could not measure SignalR ping.", error);
    }
    this.pingTimer = window.setTimeout(() => void this.samplePing(session, samples, reportedPing), PING_INTERVAL_MS);
  }
}
