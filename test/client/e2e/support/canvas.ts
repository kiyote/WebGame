import type { Page } from "@playwright/test";

export async function indicatorPixel(page: Page, offset = 0, y = 32): Promise<number[]> {
  const viewport = page.viewportSize();
  if (viewport === null) throw new Error("The game test requires a viewport.");
  return canvasPixel(page, viewport.width - 72 + offset, y);
}

export async function canvasPixel(page: Page, x: number, y: number): Promise<number[]> {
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
