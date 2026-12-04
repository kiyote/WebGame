import { expect, test } from "@playwright/test";
import type { Page, WebSocketRoute } from "@playwright/test";

async function clickConnectionButton(page: Page): Promise<void> {
  // Pixi controls are canvas hit areas, not DOM elements.
  await page.locator("canvas").click({ position: { x: 480, y: 336 } });
}

test.beforeEach(async ({ page }) => {
  await page.goto("/login");
  await page.getByLabel("Username").fill("test-player");
  await page.getByLabel("Password").fill("webgame-test-password");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL("/");
});

test("does not cache development HTML, JavaScript, or CSS", async ({ page }) => {
  for (const path of ["/", "/js/main.js", "/styles.css"]) {
    const response = await page.request.get(path);
    expect(response.ok()).toBe(true);
    expect(response.headers()["cache-control"]).toBe("no-store");
  }
});

test("reports startup errors when required markup is missing", async ({ page }) => {
  const consoleErrors: string[] = [];
  page.on("console", message => {
    if (message.type() === "error") {
      consoleErrors.push(message.text());
    }
  });
  await page.route("**/", async route => {
    const response = await route.fetch();
    const html = await response.text();
    await route.fulfill({
      response,
      body: html.replace(/<p id="system-notification"[^>]*>[\s\S]*?<\/p>/, ""),
    });
  });
  await page.goto("/");

  await expect(page.getByRole("status", { name: "Server connection status" }))
    .toHaveText("Unable to initialize WebGame.Client. Check the browser console for details.");
  await expect(page.locator("canvas")).toHaveCount(0);
  await expect.poll(() => consoleErrors.some(message =>
    message.includes("The game container or a status element is missing."))).toBe(true);
});

test("connects only when requested and prevents duplicate connections", async ({ page }) => {
  let negotiations = 0;
  const negotiationGate = Promise.withResolvers<void>();

  await page.route("**/hubs/app/negotiate?**", async route => {
    negotiations++;
    await negotiationGate.promise;
    await route.continue();
  });
  await page.goto("/");

  const status = page.getByRole("status", { name: "Server connection status" });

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
  await page.route("**/hubs/app/negotiate?**", route =>
    route.fulfill({ status: 503, body: "Unavailable" }));
  await page.goto("/");

  const status = page.getByRole("status", { name: "Server connection status" });

  await expect(status).toHaveText("Not connected to WebGame.Server.");
  await clickConnectionButton(page);
  await expect(status).toHaveText("Unable to connect to WebGame.Server.");

  await page.unroute("**/hubs/app/negotiate?**");
  await clickConnectionButton(page);
  await expect(status).toHaveText("Connected to WebGame.Server.");
});

test("can reconnect after losing an established connection", async ({ page }) => {
  const sockets: { client: WebSocketRoute; server: WebSocketRoute }[] = [];

  await page.routeWebSocket("**/hubs/app?**", client => {
    sockets.push({ client, server: client.connectToServer() });
  });
  await page.goto("/");
  await expect(page.getByRole("status", { name: "Server connection status" })).toHaveText("Not connected to WebGame.Server.");
  await clickConnectionButton(page);
  await expect(page.getByRole("status", { name: "Server connection status" })).toHaveText("Connected to WebGame.Server.");

  const socket = sockets[0];

  if (socket === undefined) {
    throw new Error("SignalR did not establish the expected WebSocket connection.");
  }

  await socket.client.close({ code: 1011, reason: "Simulated connection loss" });
  await socket.server.close({ code: 1000, reason: "Test cleanup" });
  await expect(page.getByRole("status", { name: "Server connection status" })).toHaveText("Disconnected from WebGame.Server.");
  expect(sockets).toHaveLength(1);

  await clickConnectionButton(page);
  await expect(page.getByRole("status", { name: "Server connection status" })).toHaveText("Connected to WebGame.Server.");
  expect(sockets).toHaveLength(2);
});

test("shows the latest system notification without changing connection status", async ({ page }) => {
  await page.goto("/");
  const notification = page.getByRole("status", { name: "System notification" });
  const status = page.getByRole("status", { name: "Server connection status" });

  await expect(notification).toHaveText("No system notifications received.");
  await clickConnectionButton(page);
  await expect(status).toHaveText("Connected to WebGame.Server.");
  await expect(notification).toHaveText("No system notifications received.");

  const otherPage = await page.context().newPage();
  await otherPage.goto("/");
  const negotiationResponse = otherPage.waitForResponse("**/hubs/app/negotiate?**");
  await clickConnectionButton(otherPage);
  const negotiation: unknown = await (await negotiationResponse).json();
  if (typeof negotiation !== "object" || negotiation === null ||
      !("connectionId" in negotiation) || typeof negotiation.connectionId !== "string") {
    throw new Error("SignalR negotiation did not return a connection ID.");
  }

  await expect(otherPage.getByRole("status", { name: "Server connection status" }))
    .toHaveText("Connected to WebGame.Server.");
  await expect(notification).toHaveText(`Client ${negotiation.connectionId} connected as test-player.`);
  await expect(otherPage.getByRole("status", { name: "System notification" }))
    .toHaveText("No system notifications received.");
  await expect(status).toHaveText("Connected to WebGame.Server.");

  await otherPage.close();
  await expect(notification).toHaveText(`Client ${negotiation.connectionId} disconnected as test-player.`);
  await expect(status).toHaveText("Connected to WebGame.Server.");
});
