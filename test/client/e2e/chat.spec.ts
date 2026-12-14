import { expect, test } from "@playwright/test";
import type { Page, WebSocketRoute } from "@playwright/test";
import { canvasPixel } from "./support/canvas.js";
import { chatInputPosition } from "./support/chat.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

const chatSendPosition = { x: 348, y: 562 };
const chatHistoryClip = { x: 28, y: 360, width: 352, height: 172 };
const chatStatusClip = { x: 24, y: 587, width: 360, height: 34 };

function captureHistory(page: Page): Promise<Buffer> {
  return page.screenshot({ clip: chatHistoryClip });
}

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
