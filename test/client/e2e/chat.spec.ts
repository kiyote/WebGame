import { expect, test } from "@playwright/test";
import type { Page } from "@playwright/test";
import { canvasPixel } from "./support/canvas.js";
import { chatInputPosition } from "./support/chat.js";
import { routeNotifications } from "./support/notifications.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

const chatSendPosition = { x: 348, y: 562 };
const chatHistoryClip = { x: 28, y: 360, width: 352, height: 172 };
const chatStatusClip = { x: 24, y: 587, width: 360, height: 34 };

function captureHistory(page: Page): Promise<Buffer> {
  return page.screenshot({ clip: chatHistoryClip });
}

test("shows the latest system notification without changing connection status", async ({ page }) => {
  const notifications = await routeNotifications(page);
  await signIn(page);
  const canvas = page.locator("canvas");

  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  const initial = await page.screenshot({ clip: chatStatusClip });

  notifications.send("notification", { message: "System announcement." });
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(initial)).toBe(false);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);

  const connected = await page.screenshot({ clip: chatStatusClip });
  notifications.clear();
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(connected)).toBe(false);
  await expect(canvas).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
});

test("collapses chat to live notifications and restores history and the draft", async ({ page }) => {
  const notifications = await routeNotifications(page);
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

  notifications.send("notification", { message: "Another player connected." });
  notifications.send("chat", { sender: null, message: "Received while collapsed" });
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
  const notifications = await routeNotifications(page);
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);
  const hasChatTextColor = async (color: "red" | "white"): Promise<boolean> => {
    const image = await captureHistory(page);
    return page.evaluate(async ({ base64, color }) => {
      const bytes = Uint8Array.fromBase64(base64);
      const bitmap = await createImageBitmap(new Blob([bytes], { type: "image/png" }));
      const context = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
      if (context === null) throw new Error("Could not read the chat screenshot.");
      context.drawImage(bitmap, 0, 0);
      const { data } = context.getImageData(0, 0, bitmap.width, bitmap.height);
      bitmap.close();
      const [red, green, blue] = color === "red" ? [248, 113, 113] : [249, 250, 251];
      return data.some((channel, index) => index % 4 === 0 && channel === red && data[index + 1] === green && data[index + 2] === blue);
    }, { base64: image.toString("base64"), color });
  };
  for (const payload of [
    { sender: null, message: "Normal announcement", severity: "normal" },
    { sender: "test-player", message: "Player message", severity: "important" },
  ]) {
    const before = await captureHistory(page);
    notifications.send("chat", payload);
    await expect.poll(async () => (await captureHistory(page)).equals(before)).toBe(false);
    expect(await hasChatTextColor("red")).toBe(false);
  }

  notifications.send("chat", { sender: null, message: "Important announcement", severity: "important" });
  await expect.poll(() => hasChatTextColor("red")).toBe(true);
  expect(await hasChatTextColor("white")).toBe(true);
  const beforeEdit = await captureHistory(page);
  notifications.updateLastChat("Revised");
  await expect.poll(async () => (await captureHistory(page)).equals(beforeEdit)).toBe(false);
  expect(await hasChatTextColor("red")).toBe(true);
  notifications.clear();
  await expect.poll(async () => (await hasChatTextColor("red")) || (await hasChatTextColor("white"))).toBe(false);
});

test("renders a 200-message history and keeps the scroll position as it changes", async ({ page }) => {
  const notifications = await routeNotifications(page);
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 18, 365)).toEqual([31, 41, 55, 255]);

  const announcement = (sequence: number) => ({ sender: null, message: `Announcement ${sequence}` });
  const emptyHistory = await captureHistory(page);
  notifications.appendChat([announcement(1), announcement(2)]);
  await expect.poll(async () => (await captureHistory(page)).equals(emptyHistory)).toBe(false);
  const firstRows = { x: 30, y: 356, width: 260, height: 36 };
  const oldest = await page.screenshot({ clip: firstRows });
  const scrollbarX = 376;
  const topThumbY = 370;
  const bottomThumbY = 522;
  const thumbColor = [148, 163, 184, 255];
  expect(await canvasPixel(page, scrollbarX, topThumbY)).toEqual([17, 24, 39, 255]);

  const initialStatus = await page.screenshot({ clip: chatStatusClip });
  notifications.appendChat(Array.from({ length: 197 }, (_, index) => announcement(index + 3)));
  notifications.sendEvent("SlowDown", 999);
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
  notifications.appendChat([announcement(200)]);
  notifications.sendEvent("SlowDown", 1000);
  await expect.poll(async () => (await page.screenshot({ clip: chatStatusClip })).equals(status)).toBe(false);
  expect((await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(true);
  notifications.appendChat([announcement(201)]);
  await expect.poll(async () => (await page.screenshot({ clip: firstRows })).equals(oldest)).toBe(false);
});
