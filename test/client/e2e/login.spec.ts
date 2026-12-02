import { expect, test } from "@playwright/test";

test("redirects to login, signs in, and authenticates the game connection", async ({ page }) => {
  await page.goto("/");
  await expect(page).toHaveURL(/\/login\?/);
  await expect(page.getByRole("heading", { name: "Sign in to WebGame" })).toBeVisible();
  await expect(page.locator("canvas")).toHaveCount(0);

  const anonymousNegotiation = await page.request.post("/hubs/app/negotiate?negotiateVersion=1");
  expect(anonymousNegotiation.status()).toBe(401);

  await page.getByLabel("Username").fill("player");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL("/");
  await expect(page.getByRole("status", { name: "Server connection status" }))
    .toHaveText("Not connected to WebGame.Server.");

  await page.locator("canvas").click({ position: { x: 480, y: 336 } });
  await expect(page.getByRole("status", { name: "Server connection status" }))
    .toHaveText("Connected to WebGame.Server.");

  await page.goto("/login");
  await expect(page).toHaveURL("/");
});

test("keeps invalid sign-ins on the login page", async ({ page }) => {
  await page.goto("/login");
  await page.getByLabel("Username").fill("   ");
  await page.getByRole("button", { name: "Sign in" }).click();

  await expect(page).toHaveURL("/login");
  await expect(page.getByRole("alert")).toContainText("Enter a username.");
  expect((await page.request.post("/hubs/app/negotiate?negotiateVersion=1")).status()).toBe(401);
});
