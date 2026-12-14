import { expect, test } from "@playwright/test";
import type { WebSocketRoute } from "@playwright/test";
import { canvasPixel } from "./support/canvas.js";
import { chatInputPosition } from "./support/chat.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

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
