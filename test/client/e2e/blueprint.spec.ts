import { expect, test } from "@playwright/test";
import { canvasPixel } from "./support/canvas.js";
import { routeNotifications } from "./support/notifications.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

test("renders the mirrored blueprint centered with crisp 2x pixels and joined walls", async ({ page }) => {
  const floorPixel = [177, 188, 192, 255];
  const spacePixel = [17, 24, 39, 255];
  await signIn(page);
  await expect.poll(() => canvasPixel(page, 480, 272)).toEqual(floorPixel);
  expect(await canvasPixel(page, 481, 273)).toEqual(floorPixel);
  expect(await canvasPixel(page, 480, 274)).toEqual([182, 193, 197, 255]);
  expect(await canvasPixel(page, 480, 320)).toEqual(spacePixel);
  expect(await canvasPixel(page, 406, 246)).toEqual([189, 203, 209, 255]);

  await page.setViewportSize({ width: 1100, height: 700 });
  await expect.poll(() => canvasPixel(page, 550, 302)).toEqual(floorPixel);
  expect(await canvasPixel(page, 550, 350)).toEqual(spacePixel);
  expect(await canvasPixel(page, 480, 272)).toEqual(spacePixel);
});

test("switches every ship tile when a snapshot changes the blueprint style", async ({ page }) => {
  const scene = await routeNotifications(page);
  await signIn(page);
  await expect(page.locator("canvas")).toHaveAttribute("aria-description", /^Connected to WebGame\.Server\./);
  const blueprint = {
    width: 1, height: 1,
    floors: [{ column: 0, row: 0 }],
    verticalWalls: [{ column: 1, row: 0 }],
    horizontalWalls: [{ column: 0, row: 0 }],
  };
  scene.setBlueprint({ ...blueprint, style: "01" });
  await expect.poll(() => canvasPixel(page, 480, 320)).toEqual([52, 65, 75, 255]);

  scene.setBlueprint({ ...blueprint, style: "04" });
  await expect.poll(() => canvasPixel(page, 480, 320)).toEqual([231, 219, 190, 255]);
  expect(await canvasPixel(page, 504, 320)).toEqual([242, 232, 207, 255]);
  expect(await canvasPixel(page, 505, 295)).toEqual([232, 221, 194, 255]);

  scene.clear();
  await expect.poll(() => canvasPixel(page, 480, 320)).toEqual([17, 24, 39, 255]);
});
