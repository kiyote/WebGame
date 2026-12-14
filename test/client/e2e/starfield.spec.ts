import { expect, test } from "@playwright/test";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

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

test("moves stars forward as the starfield rotates", async ({ page }) => {
  await signIn(page);
  await expect(page.locator("canvas")).toBeVisible();
  const captureStars = () => page.screenshot({
    clip: { x: 360, y: 220, width: 240, height: 200 },
    scale: "css",
  });
  const still = await captureStars();
  expect((await captureStars()).equals(still)).toBe(true);
  await page.emulateMedia({ reducedMotion: "no-preference" });
  await expect.poll(async () => page.evaluate(async ({ before, after }) => {
    async function readPixels(base64: string): Promise<ImageData> {
      const bitmap = await createImageBitmap(new Blob([Uint8Array.fromBase64(base64)], { type: "image/png" }));
      const context = new OffscreenCanvas(bitmap.width, bitmap.height).getContext("2d");
      if (context === null) throw new Error("Could not read the starfield screenshot.");
      context.drawImage(bitmap, 0, 0);
      bitmap.close();
      return context.getImageData(0, 0, 240, 200);
    }

    const [initial, current] = await Promise.all([readPixels(before), readPixels(after)]);
    const points: { x: number; y: number }[] = [];
    for (let y = 10; y < 150; y++) {
      for (let x = 10; x < 230; x++) {
        if ((initial.data[(y * initial.width + x) * 4] ?? 0) > 65) points.push({ x, y });
      }
    }
    if (points.length === 0) return 0;

    // Near the pivot, rotation alone cannot account for this much downward motion.
    let bestMatch = 0;
    for (let shift = 8; shift <= 45; shift++) {
      const matches = points.filter(({ x, y }) => {
        for (let dx = -2; dx <= 2; dx++) {
          if ((current.data[((y + shift) * current.width + x + dx) * 4] ?? 0) > 55) return true;
        }
        return false;
      });
      bestMatch = Math.max(bestMatch, matches.length / points.length);
    }
    return bestMatch;
  }, { before: still.toString("base64"), after: (await captureStars()).toString("base64") })).toBeGreaterThan(0.5);
});
