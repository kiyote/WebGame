import { expect, test } from "@playwright/test";
import type { Page, WebSocketRoute } from "@playwright/test";

async function clickConnectionButton(page: Page): Promise<void> {
  // Pixi controls are canvas hit areas, not DOM elements.
  await page.locator("canvas").click({ position: { x: 480, y: 376 } });
}

test("connects only when requested and prevents duplicate connections", async ({ page }) => {
  let negotiations = 0;
  const negotiationGate = Promise.withResolvers<void>();

  await page.route("**/hubs/game/negotiate?**", async route => {
    negotiations++;
    await negotiationGate.promise;
    await route.continue();
  });
  await page.goto("/");

  const status = page.getByRole("status");

  await expect(status).toHaveText("Not connected to WebGame.Server.");
  expect(negotiations).toBe(0);

  await clickConnectionButton(page);
  await expect(status).toHaveText("Connecting to WebGame.Server...");
  await expect.poll(() => negotiations).toBe(1);
  await clickConnectionButton(page);
  expect(negotiations).toBe(1);

  negotiationGate.resolve();
  await expect(status).toHaveText("Connected to WebGame.Server.");
  await clickConnectionButton(page);
  expect(negotiations).toBe(1);
});

test("can retry after a failed connection", async ({ page }) => {
  await page.route("**/hubs/game/negotiate?**", route =>
    route.fulfill({ status: 503, body: "Unavailable" }));
  await page.goto("/");

  const status = page.getByRole("status");

  await expect(status).toHaveText("Not connected to WebGame.Server.");
  await clickConnectionButton(page);
  await expect(status).toHaveText("Unable to connect to WebGame.Server.");

  await page.unroute("**/hubs/game/negotiate?**");
  await clickConnectionButton(page);
  await expect(status).toHaveText("Connected to WebGame.Server.");
});

test("can reconnect after losing an established connection", async ({ page }) => {
  const sockets: { client: WebSocketRoute; server: WebSocketRoute }[] = [];

  await page.routeWebSocket("**/hubs/game?**", client => {
    sockets.push({ client, server: client.connectToServer() });
  });
  await page.goto("/");
  await expect(page.getByRole("status")).toHaveText("Not connected to WebGame.Server.");
  await clickConnectionButton(page);
  await expect(page.getByRole("status")).toHaveText("Connected to WebGame.Server.");

  const socket = sockets[0];

  if (socket === undefined) {
    throw new Error("SignalR did not establish the expected WebSocket connection.");
  }

  await socket.client.close({ code: 1011, reason: "Simulated connection loss" });
  await socket.server.close({ code: 1000, reason: "Test cleanup" });
  await expect(page.getByRole("status")).toHaveText("Disconnected from WebGame.Server.");
  expect(sockets).toHaveLength(1);

  await clickConnectionButton(page);
  await expect(page.getByRole("status")).toHaveText("Connected to WebGame.Server.");
  expect(sockets).toHaveLength(2);
});
