import { expect, test } from "@playwright/test";
import type { WebSocketRoute } from "@playwright/test";
import { canvasPixel, indicatorPixel } from "./support/canvas.js";
import { chatInputPosition } from "./support/chat.js";
import { routeNotifications } from "./support/notifications.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

test("shows measured average ping in the canvas tooltip only on hover", async ({ page }) => {
  await signIn(page);
  const canvas = page.locator("canvas");
  await expect(canvas).toHaveAttribute("aria-description", /Average ping: \d+ ms$/);

  const background = [17, 24, 39, 255];
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual(background);
  await page.getByRole("button", { name: "Connected players" }).hover();
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual([51, 65, 85, 255]);
  await canvas.hover({ position: { x: 480, y: 32 } });
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual(background);
});

test("the roster shows each active connection and its reported ping", async ({ page }) => {
  await signIn(page);
  const toggle = page.getByRole("button", { name: "Connected players" });
  const roster = page.getByRole("region", { name: "Connected players" });
  await toggle.click();
  await expect(roster.getByRole("listitem")).toHaveCount(1);
  await expect(roster.getByRole("listitem")).toContainText("test-player");
  await expect(roster.getByText(/^\d+ ms$/)).toBeVisible();

  const other = await page.context().newPage();
  try {
    await other.goto("/");
    await expect(roster.getByRole("listitem")).toHaveCount(2);
  } finally {
    await other.close();
  }
  await expect(roster.getByRole("listitem")).toHaveCount(1);
  await toggle.press("Escape");
  await expect(roster).toBeHidden();
  await expect(toggle).toHaveAttribute("aria-expanded", "false");
});

test("the roster scrolls after ten rows and leaves chat interactive", async ({ page }) => {
  const scene = await routeNotifications(page);
  await signIn(page);
  await page.getByRole("button", { name: "Connected players" }).click();
  await expect(page.locator("canvas")).toHaveAttribute("aria-description", /Average ping: \d+ ms$/);
  scene.setPlayers(Array.from({ length: 11 }, (_, i) => ({
    name: `Player ${String(i + 1).padStart(2, "0")}`,
    pingMs: i === 0 ? null : i,
  })));
  const list = page.getByRole("list", { name: "Player names and estimated ping" });
  await expect(list.getByRole("listitem")).toHaveCount(11);
  await expect(list.getByText("Unavailable", { exact: true })).toBeVisible();
  const rows = await list.evaluate(element => ({
    visible: element.clientHeight / (element.firstElementChild?.getBoundingClientRect().height ?? 1),
    total: element.scrollHeight / (element.firstElementChild?.getBoundingClientRect().height ?? 1),
  }));
  expect(rows).toEqual({ visible: 10, total: 11 });
  await list.hover();
  await page.mouse.wheel(0, 100);
  await expect.poll(() => list.evaluate(element => element.scrollTop)).toBeGreaterThan(0);
  await page.locator("canvas").click({ position: chatInputPosition });
  await expect(page.getByRole("textbox", { name: "Chat message" })).toBeFocused();
  await expect(list).toBeVisible();
});

test("shows the unplugged icon while reconnecting after a connection loss", async ({ page }) => {
  const sockets: { client: WebSocketRoute; server: WebSocketRoute; watches: number }[] = [];
  const reconnectGate = Promise.withResolvers<void>();

  await page.routeWebSocket("**/hubs/app?**", client => {
    const socket = { client, server: client.connectToServer(), watches: 0 };
    sockets.push(socket);
    client.onMessage(message => {
      if (typeof message === "string" && message.includes('"target":"WatchScene"')) socket.watches++;
      socket.server.send(message);
    });
  });
  await signIn(page);
  const canvas = page.locator("canvas");
  await expect(canvas).toHaveAttribute("aria-description", /Average ping: \d+ ms$/);

  const socket = sockets[0];

  if (socket === undefined) {
    throw new Error("SignalR did not establish the expected WebSocket connection.");
  }

  await page.route("**/hubs/app/negotiate?**", async route => {
    await reconnectGate.promise;
    await route.continue();
  });
  try {
    await socket.client.close({ code: 1011, reason: "Simulated connection loss" });
    await socket.server.close({ code: 1000, reason: "Test cleanup" });
    await expect(canvas).toHaveAttribute("aria-description", "Reconnecting to WebGame.Server...");
    await expect.poll(() => canvasPixel(page, 320, 562)).toEqual([75, 85, 99, 255]);
    await expect.poll(() => indicatorPixel(page)).toEqual([17, 24, 39, 255]);
    await expect.poll(() => indicatorPixel(page, -10)).toEqual([249, 250, 251, 255]);
    expect(sockets).toHaveLength(1);
  } finally {
    reconnectGate.resolve();
  }

  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  await expect.poll(() => canvasPixel(page, 320, 562)).toEqual([37, 99, 235, 255]);
  await expect.poll(() => indicatorPixel(page)).toEqual([74, 222, 128, 255]);
  expect(sockets).toHaveLength(2);
  await expect.poll(() => sockets.map(connection => connection.watches)).toEqual([1, 1]);
});
