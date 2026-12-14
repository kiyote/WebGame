import { expect, test } from "@playwright/test";
import { canvasPixel, indicatorPixel } from "./support/canvas.js";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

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
