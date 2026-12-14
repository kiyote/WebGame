import { expect, test } from "@playwright/test";
import type { Page, WebSocketRoute } from "@playwright/test";

test.use({ reducedMotion: "reduce" });

async function indicatorPixel(page: Page, offset = 0, y = 32): Promise<number[]> {
  const viewport = page.viewportSize();
  if (viewport === null) throw new Error("The game test requires a viewport.");
  return canvasPixel(page, viewport.width - 72 + offset, y);
}

async function canvasPixel(page: Page, x: number, y: number): Promise<number[]> {
  const pixel = await page.screenshot({
    clip: { x, y, width: 1, height: 1 },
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

const chatInputPosition = { x: 60, y: 562 };
const chatSendPosition = { x: 348, y: 562 };
const chatHistoryClip = { x: 28, y: 360, width: 352, height: 172 };
const chatStatusClip = { x: 24, y: 587, width: 360, height: 34 };

function captureHistory(page: Page): Promise<Buffer> {
  return page.screenshot({ clip: chatHistoryClip });
}

async function signIn(page: Page): Promise<void> {
  await page.goto("/login");
  await page.getByLabel("Username").fill("test-player");
  await page.getByLabel("Password").fill("webgame-test-password");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL("/");
}

test("does not cache development HTML, JavaScript, or CSS", async ({ page }) => {
  await signIn(page);
  for (const path of ["/", "/js/main.js", "/styles.css"]) {
    const response = await page.request.get(path);
    expect(response.ok()).toBe(true);
    expect(response.headers()["cache-control"]).toBe("no-store");
  }
});

test("reports startup errors when required markup is missing", async ({ page }) => {
  await signIn(page);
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
      body: html.replace('id="game"', 'id="missing-game"'),
    });
  });
  await page.goto("/");

  await expect(page.locator("canvas")).toHaveCount(0);
  await expect(page.getByRole("status")).toHaveText("Could not initialize the game.");
  await expect.poll(() => consoleErrors.some(message =>
    message.includes("The game container is missing."))).toBe(true);
});

test("shows Connecting before JavaScript loads and until the game is connected", async ({ page }) => {
  let negotiations = 0;
  const scriptGate = Promise.withResolvers<void>();
  const negotiationGate = Promise.withResolvers<void>();

  await page.route("**/js/main.js", async route => {
    await scriptGate.promise;
    await route.continue();
  });
  await page.route("**/hubs/app/negotiate?**", async route => {
    negotiations++;
    await negotiationGate.promise;
    await route.continue();
  });
  const canvas = page.locator("canvas");
  const status = page.getByRole("status");

  const signedIn = signIn(page);
  try {
    await expect(page).toHaveURL("/");
    await expect(status).toBeVisible();
    await expect(status).toHaveText("Connecting...");
    await expect(canvas).toHaveCount(0);

    scriptGate.resolve();
    await signedIn;
    await expect(canvas).toHaveAttribute("aria-description", "Connecting to WebGame.Server...");
    await expect.poll(() => negotiations).toBe(1);
    await expect(status).toBeVisible();
    await expect(status).toHaveText("Connecting...");
    await expect(canvas).toBeHidden();
    await expect(page.getByRole("button", { name: "Reconnect" })).toBeHidden();
    for (const viewport of [{ width: 480, height: 640 }, { width: 960, height: 640 }]) {
      await page.setViewportSize(viewport);
      await expect(canvas).toHaveCSS("width", `${viewport.width}px`);
      await expect(status).toBeInViewport();
    }
    expect(negotiations).toBe(1);
  } finally {
    scriptGate.resolve();
    negotiationGate.resolve();
  }

  await expect(status).toBeHidden();
  await expect(canvas).toBeVisible();
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  await expect.poll(() => indicatorPixel(page)).toEqual([74, 222, 128, 255]);
  expect(negotiations).toBe(1);
});

test("can retry after a failed connection", async ({ page }) => {
  await page.route("**/hubs/app/negotiate?**", route =>
    route.fulfill({ status: 503, body: "Unavailable" }));
  await signIn(page);

  const canvas = page.locator("canvas");

  await expect(page.getByRole("status")).toHaveText("Unable to connect to the server.");
  await expect(canvas).toBeHidden();

  await page.unroute("**/hubs/app/negotiate?**");
  await page.getByRole("button", { name: "Reconnect" }).click();
  await expect(canvas).toBeVisible();
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
});

test("renders visibly tinted stars in the canvas background before and after resizing", async ({ page }) => {
  await signIn(page);
  const canvas = page.locator("canvas");
  await expect(canvas).toBeVisible();

  for (const viewport of [{ width: 960, height: 640 }, { width: 480, height: 640 }]) {
    await page.setViewportSize(viewport);
    await expect(canvas).toHaveCSS("width", `${viewport.width}px`);
    const screenshot = await page.screenshot({
      clip: { x: 20, y: 80, width: viewport.width - 40, height: 240 },
      scale: "css",
    });
    const starPixels = await page.evaluate(async (base64) => {
      const bitmap = await createImageBitmap(new Blob([Uint8Array.fromBase64(base64)], { type: "image/png" }));
      const context = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
      if (context === null) throw new Error("Could not read the starfield screenshot.");
      context.drawImage(bitmap, 0, 0);
      const { data } = context.getImageData(0, 0, bitmap.width, bitmap.height);
      bitmap.close();
      let bright = 0;
      let warm = 0;
      for (let i = 0; i < data.length; i += 4) {
        const red = data[i];
        const green = data[i + 1];
        if (red === undefined || green === undefined || red <= 45) continue;
        bright++;
        if (red > green + 16) warm++;
      }
      return { bright, warm };
    }, screenshot.toString("base64"));
    expect(starPixels.warm).toBeGreaterThan(0);
    expect(starPixels.warm).toBeLessThan(starPixels.bright / 2);
  }
});

test("animates the starfield when reduced motion is not requested", async ({ page }) => {
  await signIn(page);
  await expect(page.locator("canvas")).toBeVisible();
  const captureStars = () => page.screenshot({
    clip: { x: 700, y: 80, width: 240, height: 200 },
    scale: "css",
  });
  const still = await captureStars();
  await page.emulateMedia({ reducedMotion: "no-preference" });
  await expect.poll(async () => (await captureStars()).equals(still)).toBe(false);
});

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

test("shows the latest system notification without changing connection status", async ({ page }) => {
  await signIn(page);
  const canvas = page.locator("canvas");

  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  const initial = await page.screenshot({ clip: chatStatusClip });

  const otherPage = await page.context().newPage();
  let otherServer: WebSocketRoute | undefined;
  await otherPage.routeWebSocket("**/hubs/app?**", client => {
    otherServer = client.connectToServer();
  });
  await otherPage.goto("/");
  await expect.poll(() => canvasPixel(otherPage, 18, 365)).toEqual([31, 41, 55, 255]);
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(initial)).toBe(false);
  expect((await otherPage.screenshot({ clip: chatStatusClip })).equals(initial)).toBe(true);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);

  const connected = await page.screenshot({ clip: chatStatusClip });
  if (otherServer === undefined) throw new Error("The second client did not establish a WebSocket connection.");
  await otherServer.close({ code: 1000, reason: "Test disconnect" });
  await otherPage.close();
  await page.bringToFront();
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(connected)).toBe(false);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
});

test("collapses chat to live notifications and restores history and the draft", async ({ page }) => {
  let socket: WebSocketRoute | undefined;
  await page.routeWebSocket("**/hubs/app?**", client => {
    socket = client;
    client.connectToServer();
  });
  await signIn(page);
  const canvas = page.locator("canvas");
  const input = page.getByRole("textbox", { name: "Chat message" });
  const panelFill = [31, 41, 55, 255];
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual(panelFill);
  expect((await canvasPixel(page, 28, 334))[0]).toBeGreaterThan(200);
  expect((await canvasPixel(page, 28, 330))[0]).toBeLessThan(100);
  const emptyHistory = await captureHistory(page);
  const notification = await page.screenshot({ clip: chatStatusClip });

  await canvas.click({ position: chatInputPosition });
  await input.fill("Unsent draft");
  await canvas.click({ position: { x: 28, y: 332 } });
  await expect(input).toHaveCount(0);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([17, 24, 39, 255]);
  expect(await canvasPixel(page, 80, 580)).toEqual(panelFill);
  expect((await canvasPixel(page, 28, 562))[0]).toBeGreaterThan(200);
  expect((await canvasPixel(page, 28, 566))[0]).toBeLessThan(100);
  expect((await page.screenshot({ clip: chatStatusClip })).equals(notification)).toBe(true);
  await canvas.click({ position: chatInputPosition });
  await expect(input).toHaveCount(0);

  if (socket === undefined) throw new Error("SignalR did not establish a WebSocket connection.");
  socket.send(JSON.stringify({
    type: 1, target: "ClientConnected", arguments: ["Another player connected."],
  }) + "\u001e");
  socket.send(JSON.stringify({
    type: 1, target: "ChatMessage", arguments: [{ sender: null, message: "Received while collapsed" }],
  }) + "\u001e");
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(notification)).toBe(false);

  await canvas.click({ position: { x: 28, y: 564 } });
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual(panelFill);
  await expect.poll(async () => (await captureHistory(page)).equals(emptyHistory)).toBe(false);
  await canvas.click({ position: chatInputPosition });
  await expect(input).toBeFocused();
  await expect(input).toHaveValue("Unsent draft");
});

test("sends chat to both clients and keeps focus in the fixed-width input", async ({ page }) => {
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  const input = page.locator('input[aria-label="Chat message"]');
  await expect(input).toHaveCount(0);

  const otherPage = await page.context().newPage();
  await otherPage.goto("/");
  await expect.poll(() => canvasPixel(otherPage, 18, 365)).toEqual([31, 41, 55, 255]);
  const emptyHistory = await captureHistory(page);

  await page.bringToFront();
  await page.locator("canvas").hover({ position: chatInputPosition });
  await expect(page.locator("canvas")).toHaveCSS("cursor", "text");
  await page.locator("canvas").click({ position: chatInputPosition });
  await expect(input).toBeFocused();
  const inputWidth = await input.evaluate(element => element.clientWidth);
  const inputTextClip = { x: 37, y: 553, width: 250, height: 18 };
  const message = "<test> " + "Long chat message. ".repeat(12) + "End of draft";
  await input.fill(message);
  await input.press("Home");
  const leadingText = await page.screenshot({ clip: inputTextClip });
  await input.press("End");
  await expect.poll(async () => (await page.screenshot({ clip: inputTextClip })).equals(leadingText)).toBe(false);
  expect(await input.evaluate(element => element.clientWidth)).toBe(inputWidth);
  await page.locator("canvas").click({ position: { x: 420, y: 562 } });
  await expect(input).toHaveCount(0);
  expect((await captureHistory(page)).equals(emptyHistory)).toBe(true);
  await page.locator("canvas").click({ position: chatInputPosition });
  await expect(input).toHaveValue(message);
  await input.press("Enter");
  await expect(input).toBeFocused();
  await expect(input).toHaveValue("");
  await expect.poll(async () => (await captureHistory(page)).equals(emptyHistory)).toBe(false);
  const sentHistory = await captureHistory(page);
  await expect.poll(async () => (await captureHistory(otherPage)).equals(sentHistory)).toBe(true);

  const otherInput = otherPage.locator('input[aria-label="Chat message"]');
  await otherPage.bringToFront();
  await otherPage.locator("canvas").click({ position: chatInputPosition });
  await otherInput.fill("Reply from the other tab");
  await otherPage.locator("canvas").click({ position: chatSendPosition });
  await expect(otherInput).toBeFocused();
  await expect(otherInput).toHaveValue("");
  await expect.poll(async () => (await captureHistory(page)).equals(sentHistory)).toBe(false);
  const repliedHistory = await captureHistory(page);
  await expect.poll(async () => (await captureHistory(otherPage)).equals(repliedHistory)).toBe(true);
});

test("opens Options, resizes chat text by 50 percent, and restores the saved size", async ({ page }) => {
  let socket: WebSocketRoute | undefined;
  await page.routeWebSocket("**/hubs/app?**", client => {
    socket = client;
    client.connectToServer();
  });
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  const sendSampleMessage = (): void => {
    if (socket === undefined) throw new Error("SignalR did not establish a WebSocket connection.");
    socket.send(JSON.stringify({
      type: 1, target: "ChatMessage", arguments: [{ sender: null, message: "WWWWWWWWW" }],
    }) + "\u001e");
  };

  const chatTextWidth = async (): Promise<number> => {
    const shot = await page.screenshot({ clip: { x: 30, y: 356, width: 336, height: 45 } });
    return page.evaluate(async base64 => {
      const bytes = Uint8Array.fromBase64(base64);
      const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
      const { width, height } = bitmap;
      const context = new OffscreenCanvas(width, height).getContext("2d");
      if (context === null) throw new Error("Could not read the chat screenshot.");
      context.drawImage(bitmap, 0, 0);
      bitmap.close();
      const { data } = context.getImageData(0, 0, width, height);
      let left = width;
      let right = -1;
      for (let index = 0; index < data.length; index += 4) {
        if ((data[index] ?? 0) > 220 && (data[index + 1] ?? 0) > 220 && (data[index + 2] ?? 0) > 220) {
          const x = (index / 4) % width;
          left = Math.min(left, x);
          right = Math.max(right, x);
        }
      }
      return Math.max(0, right - left + 1);
    }, shot.toString("base64"));
  };
  sendSampleMessage();
  await expect.poll(chatTextWidth).toBeGreaterThan(0);
  const defaultWidth = await chatTextWidth();

  const canvas = page.locator("canvas");
  const gear = { x: 928, y: 32 };
  await expect.poll(() => canvasPixel(page, gear.x, gear.y - 6)).toEqual([249, 250, 251, 255]);
  await expect.poll(() => canvasPixel(page, gear.x, gear.y + 6)).toEqual([249, 250, 251, 255]);
  expect(await canvasPixel(page, gear.x, gear.y)).toEqual([51, 65, 85, 255]);
  const dialogPixel = (): Promise<number[]> => canvasPixel(page, 315, 225);
  await canvas.click({ position: gear });
  await expect.poll(dialogPixel).toEqual([31, 41, 55, 255]);
  await canvas.click({ position: chatInputPosition });
  await expect(page.locator('input[aria-label="Chat message"]')).toHaveCount(0);
  await canvas.click({ position: { x: 550, y: 284 } });
  await page.keyboard.press("Escape");
  await expect.poll(dialogPixel).toEqual([17, 24, 39, 255]);
  await expect.poll(async () => (await chatTextWidth()) / defaultWidth).toBeGreaterThan(1.45);
  const largeWidth = await chatTextWidth();
  expect(largeWidth / defaultWidth).toBeLessThan(1.55);

  socket = undefined;
  await page.reload();
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  sendSampleMessage();
  await expect.poll(chatTextWidth).toBe(largeWidth);
  await canvas.click({ position: gear });
  await expect.poll(dialogPixel).toEqual([31, 41, 55, 255]);
  await expect.poll(() => canvasPixel(page, 505, 284)).toEqual([37, 99, 235, 255]);
  await canvas.click({ position: { x: 410, y: 284 } });
  await canvas.click({ position: { x: 480, y: 432 } });
  await expect.poll(dialogPixel).toEqual([17, 24, 39, 255]);
  await expect.poll(chatTextWidth).toBe(defaultWidth);

  await page.reload();
  await canvas.click({ position: gear });
  await expect.poll(() => canvasPixel(page, 365, 284)).toEqual([37, 99, 235, 255]);
});

test("widens the chat window by 50 percent and restores the saved width", async ({ page }) => {
  await signIn(page);
  const canvas = page.locator("canvas");
  const gear = { x: 928, y: 32 };
  const close = { x: 480, y: 432 };
  const panelFill = [31, 41, 55, 255];
  const canvasFill = [17, 24, 39, 255];
  const expectChatWidth = async (width: number): Promise<void> => {
    const right = 12 + width;
    await expect.poll(() => canvasPixel(page, right - 2, 400)).toEqual(panelFill);
    expect(await canvasPixel(page, right + 2, 400)).toEqual(canvasFill);
  };

  const defaultWidth = 384;
  await expectChatWidth(defaultWidth);
  await canvas.click({ position: gear });
  await expect.poll(() => canvasPixel(page, 365, 368)).toEqual([37, 99, 235, 255]);
  await canvas.click({ position: { x: 550, y: 368 } });
  await canvas.click({ position: close });
  await expectChatWidth(defaultWidth * 1.5);

  await canvas.click({ position: { x: 475, y: 562 } });
  const input = page.getByRole("textbox", { name: "Chat message" });
  await expect(input).toBeFocused();
  await input.fill("Sent from the wide chat");
  await canvas.click({ position: { x: 540, y: 562 } });
  await expect(input).toHaveValue("");

  await page.reload();
  await expectChatWidth(defaultWidth * 1.5);
  await page.setViewportSize({ width: 480, height: 640 });
  await expect.poll(() => canvasPixel(page, 466, 460)).toEqual(panelFill);
  expect(await canvasPixel(page, 470, 460)).toEqual(canvasFill);

  await page.setViewportSize({ width: 960, height: 640 });
  await expectChatWidth(defaultWidth * 1.5);
  await canvas.click({ position: gear });
  await expect.poll(() => canvasPixel(page, 505, 368)).toEqual([37, 99, 235, 255]);
  await canvas.click({ position: { x: 410, y: 368 } });
  await canvas.click({ position: close });
  await expectChatWidth(defaultWidth);

  await page.reload();
  await expectChatWidth(defaultWidth);
});

test("renders only important system chat in red", async ({ page }) => {
  let socket: WebSocketRoute | undefined;
  await page.routeWebSocket("**/hubs/app?**", client => {
    socket = client;
    client.connectToServer();
  });
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  if (socket === undefined) throw new Error("SignalR did not establish a WebSocket connection.");

  const hasRedChatText = async (): Promise<boolean> => {
    const image = await captureHistory(page);
    return page.evaluate(async base64 => {
      const bytes = Uint8Array.fromBase64(base64);
      const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
      const context = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
      if (context === null) throw new Error("Could not read the chat screenshot.");
      context.drawImage(bitmap, 0, 0);
      const { data } = context.getImageData(0, 0, bitmap.width, bitmap.height);
      bitmap.close();
      return data.some((red, index) => index % 4 === 0 && red === 248 && data[index + 1] === 113 && data[index + 2] === 113);
    }, image.toString("base64"));
  };
  for (const payload of [
    { sender: null, message: "Normal announcement", severity: "normal" },
    { sender: "test-player", message: "Player message", severity: "important" },
  ]) {
    const before = await captureHistory(page);
    socket.send(JSON.stringify({ type: 1, target: "ChatMessage", arguments: [payload] }) + "\u001e");
    await expect.poll(async () => (await captureHistory(page)).equals(before)).toBe(false);
    expect(await hasRedChatText()).toBe(false);
  }

  socket.send(JSON.stringify({
    type: 1,
    target: "ChatMessage",
    arguments: [{ sender: null, message: "Important announcement", severity: "important" }],
  }) + "\u001e");
  await expect.poll(hasRedChatText).toBe(true);
});

test("keeps only the latest 100 chat messages and scrolls to the latest", async ({ page }) => {
  let socket: WebSocketRoute | undefined;
  await page.routeWebSocket("**/hubs/app?**", client => {
    socket = client;
    client.connectToServer();
  });
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  if (socket === undefined) throw new Error("SignalR did not establish a WebSocket connection.");

  const sendAnnouncement = (client: WebSocketRoute, sequence: number): void => {
    client.send(JSON.stringify({
      type: 1,
      target: "ChatMessage",
      arguments: [{ sender: null, message: `Announcement ${sequence}`, sequence }],
    }) + "\u001e");
  };
  const emptyHistory = await captureHistory(page);
  sendAnnouncement(socket, 1);
  sendAnnouncement(socket, 2);
  await expect.poll(async () => (await captureHistory(page)).equals(emptyHistory)).toBe(false);
  const firstRows = { x: 30, y: 356, width: 260, height: 36 };
  const oldest = await page.screenshot({ clip: firstRows });
  const scrollbarX = 376;
  const topThumbY = 370;
  const bottomThumbY = 522;
  const thumbColor = [148, 163, 184, 255];
  expect(await canvasPixel(page, scrollbarX, topThumbY)).toEqual([17, 24, 39, 255]);

  const initialStatus = await page.screenshot({ clip: chatStatusClip });
  for (let sequence = 3; sequence <= 99; sequence++) {
    sendAnnouncement(socket, sequence);
  }
  socket.send('{"type":1,"target":"SlowDown","arguments":[999]}\u001e');
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(initialStatus)).toBe(false);
  await expect.poll(() => canvasPixel(page, scrollbarX, bottomThumbY)).toEqual(thumbColor);
  const latest = await page.screenshot({ clip: firstRows });
  expect(latest.equals(oldest)).toBe(false);

  await page.mouse.move(scrollbarX, bottomThumbY);
  await page.mouse.wheel(0, -10_000);
  await expect.poll(() => canvasPixel(page, scrollbarX, topThumbY)).toEqual(thumbColor);
  await expect.poll(async () => (await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(true);

  await page.mouse.move(scrollbarX, topThumbY);
  await page.mouse.down();
  await page.mouse.move(410, 550, { steps: 5 });
  await page.mouse.up();
  await expect.poll(() => canvasPixel(page, scrollbarX, bottomThumbY)).toEqual(thumbColor);
  await expect.poll(async () => (await page.screenshot({ clip: firstRows })).equals(latest)).toBe(true);

  await page.mouse.move(150, 420);
  await page.mouse.wheel(0, -10_000);
  await expect.poll(async () => (await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(true);

  const status = await page.screenshot({ clip: chatStatusClip });
  sendAnnouncement(socket, 100);
  socket.send('{"type":1,"target":"SlowDown","arguments":[1000]}\u001e');
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(status)).toBe(false);
  expect((await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(true);
  sendAnnouncement(socket, 101);
  await expect.poll(async () => (await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(false);
});
