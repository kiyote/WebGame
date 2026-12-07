import { expect, test } from "@playwright/test";
import type { Page, WebSocketRoute } from "@playwright/test";

async function clickConnectionButton(page: Page): Promise<void> {
  // Pixi controls are canvas hit areas, not DOM elements.
  await page.locator("canvas").click({ position: { x: 480, y: 336 } });
}

async function indicatorPixel(page: Page, offset = 0, y = 32): Promise<number[]> {
  const viewport = page.viewportSize();
  if (viewport === null) throw new Error("The game test requires a viewport.");
  const pixel = await page.screenshot({
    clip: { x: viewport.width - 32 + offset, y, width: 1, height: 1 },
    scale: "css",
  });
  return page.evaluate(async (base64) => {
    const bytes = Uint8Array.fromBase64(base64);
    const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
    const context = new OffscreenCanvas(1, 1).getContext("2d");
    if (context === null) throw new Error("Could not read the screenshot pixel.");
    context.drawImage(bitmap, 0, 0);
    bitmap.close();
    return Array.from(context.getImageData(0, 0, 1, 1).data);
  }, pixel.toString("base64"));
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
      body: html.replace('<main id="game" aria-label="WebGame.Client"></main>', ""),
    });
  });
  await page.goto("/");

  await expect(page.locator("canvas")).toHaveCount(0);
  await expect.poll(() => consoleErrors.some(message =>
    message.includes("The game container is missing."))).toBe(true);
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

  const canvas = page.locator("canvas");

  await expect(canvas).toHaveAttribute("aria-description", "Not connected to WebGame.Server.");
  for (const viewport of [{ width: 480, height: 640 }, { width: 960, height: 640 }]) {
    await page.setViewportSize(viewport);
    await expect(canvas).toHaveCSS("width", `${viewport.width}px`);
    await expect.poll(() => indicatorPixel(page)).toEqual([248, 113, 113, 255]);
  }
  expect(negotiations).toBe(0);

  await clickConnectionButton(page);
  await expect(canvas).toHaveAttribute("aria-description", "Connecting to WebGame.Server...");
  await expect.poll(() => negotiations).toBe(1);
  await clickConnectionButton(page);
  expect(negotiations).toBe(1);

  negotiationGate.resolve();
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  await expect.poll(() => indicatorPixel(page)).toEqual([74, 222, 128, 255]);
  await clickConnectionButton(page);
  expect(negotiations).toBe(1);
});

test("can retry after a failed connection", async ({ page }) => {
  await page.route("**/hubs/app/negotiate?**", route =>
    route.fulfill({ status: 503, body: "Unavailable" }));
  await page.goto("/");

  const canvas = page.locator("canvas");

  await expect(canvas).toHaveAttribute("aria-description", "Not connected to WebGame.Server.");
  await clickConnectionButton(page);
  await expect(canvas).toHaveAttribute("aria-description", "Unable to connect to WebGame.Server.");

  await page.unroute("**/hubs/app/negotiate?**");
  await clickConnectionButton(page);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
});

test("shows measured average ping in the canvas tooltip only on hover", async ({ page }) => {
  await page.goto("/");
  const canvas = page.locator("canvas");
  await clickConnectionButton(page);
  await expect(canvas).toHaveAttribute("aria-description", /Average ping: \d+ ms$/);

  const background = [17, 24, 39, 255];
  await expect.poll(() => indicatorPixel(page, 10, 59)).toEqual(background);
  await canvas.hover({ position: { x: 928, y: 32 } });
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
  await page.goto("/");
  const canvas = page.locator("canvas");
  await clickConnectionButton(page);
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
    await expect.poll(() => indicatorPixel(page)).toEqual([17, 24, 39, 255]);
    await expect.poll(() => indicatorPixel(page, -10)).toEqual([249, 250, 251, 255]);
    expect(sockets).toHaveLength(1);
  } finally {
    reconnectGate.resolve();
  }

  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  await expect.poll(() => indicatorPixel(page)).toEqual([74, 222, 128, 255]);
  expect(sockets).toHaveLength(2);
});

test("shows the latest system notification without changing connection status", async ({ page }) => {
  await page.goto("/");
  const canvas = page.locator("canvas");
  const notificationClip = { x: 300, y: 384, width: 360, height: 64 };

  await clickConnectionButton(page);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  const initialNotification = await page.screenshot({ clip: notificationClip });

  const otherPage = await page.context().newPage();
  await otherPage.goto("/");
  await clickConnectionButton(otherPage);
  await expect(otherPage.locator("canvas")).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  await expect.poll(async () => (await page.screenshot({ clip: notificationClip })).equals(initialNotification)).toBe(false);
  expect((await otherPage.screenshot({ clip: notificationClip })).equals(initialNotification)).toBe(true);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);

  const connectedNotification = await page.screenshot({ clip: notificationClip });
  await otherPage.close();
  await expect.poll(async () => (await page.screenshot({ clip: notificationClip })).equals(connectedNotification)).toBe(false);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
});
