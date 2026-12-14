import { expect, test } from "@playwright/test";
import type { WebSocketRoute } from "@playwright/test";
import { canvasPixel, indicatorPixel } from "./support/canvas.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

test("shows measured average ping in the canvas tooltip only on hover", async ({ page }) => {
  await signIn(page);
  const canvas = page.locator("canvas");
  await expect(canvas).toHaveAttribute("aria-description", /Average ping: \d+ ms$/);

  const background = [17, 24, 39, 255];
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual(background);
  await canvas.hover({ position: { x: 888, y: 32 } });
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual([51, 65, 85, 255]);
  await canvas.hover({ position: { x: 480, y: 32 } });
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual(background);
});

test("shows the unplugged icon while reconnecting after a connection loss", async ({ page }) => {
  const sockets: { client: WebSocketRoute; server: WebSocketRoute }[] = [];
  const reconnectGate = Promise.withResolvers<void>();

  await page.routeWebSocket("**/hubs/app?**", client => {
    sockets.push({ client, server: client.connectToServer() });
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
});
