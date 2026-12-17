import type { Player } from "../network/Player.js";

export class PlayerRoster {
  private readonly trigger: HTMLButtonElement;
  private readonly panel: HTMLElement;
  private readonly list: HTMLUListElement;
  private connected = false;
  private blocked = false;

  constructor(host: HTMLElement, showPingTooltip: (visible: boolean) => void) {
    const trigger = host.querySelector<HTMLButtonElement>("#player-roster-toggle");
    const panel = host.querySelector<HTMLElement>("#player-roster");
    const list = panel?.querySelector("ul");
    if (!trigger || !panel || !list) {
      throw new Error("The player roster is missing required markup.");
    }

    this.trigger = trigger;
    this.panel = panel;
    this.list = list;
    trigger.addEventListener("pointerenter", () => showPingTooltip(panel.hasAttribute("hidden")));
    trigger.addEventListener("pointerleave", () => showPingTooltip(false));
    trigger.addEventListener("click", () => {
      showPingTooltip(false);
      this.setOpen(panel.hasAttribute("hidden"));
    });
    host.addEventListener("keydown", event => {
      if (event.key === "Escape" && !panel.hidden) {
        this.setOpen(false);
        trigger.focus();
        event.preventDefault();
      }
    });
  }

  setConnected(connected: boolean): void {
    this.connected = connected;
    if (!connected) this.list.replaceChildren();
    this.updateAvailability();
  }

  setBlocked(blocked: boolean): void {
    this.blocked = blocked;
    this.updateAvailability();
  }

  setPlayers(players: readonly Player[]): void {
    const scrollTop = this.list.scrollTop;
    const rows = [...players].sort((a, b) => a.name.localeCompare(b.name)).map(player => {
      const row = document.createElement("li");
      const name = document.createElement("span");
      const latency = document.createElement("span");
      name.textContent = player.name;
      name.title = player.name;
      latency.textContent = player.pingMs === null ? "Unavailable" : `${player.pingMs} ms`;
      row.append(name, latency);
      return row;
    });
    this.list.replaceChildren(...rows);
    this.list.scrollTop = scrollTop;
  }

  private updateAvailability(): void {
    this.trigger.hidden = !this.connected || this.blocked;
    if (this.trigger.hidden) this.setOpen(false);
  }

  private setOpen(open: boolean): void {
    this.panel.hidden = !open;
    this.trigger.setAttribute("aria-expanded", String(open));
  }
}
