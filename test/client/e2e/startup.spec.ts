import { expect, test } from "@playwright/test";
import { signIn } from "./support/sign-in.js";

test.use({ reducedMotion: "reduce" });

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
