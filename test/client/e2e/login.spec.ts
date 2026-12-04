import { expect, test } from "@playwright/test";

for (const width of [320, 960]) {
  test(`stacks the login fields at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 640 });
    await page.goto("/login");

    const form = page.getByRole("button", { name: "Sign in" });
    const rows = [
      page.locator('label[for="UserName"]'),
      page.getByLabel("Username"),
      page.locator('label[for="Password"]'),
      page.getByLabel("Password"),
      form,
    ];
    let previousBottom = 0;
    for (const row of rows) {
      await expect(row).toBeVisible();
      const box = await row.boundingBox();
      if (!box) throw new Error("Login row has no layout box");
      expect(box.y).toBeGreaterThanOrEqual(previousBottom);
      expect(box.x).toBeGreaterThanOrEqual(0);
      expect(box.x + box.width).toBeLessThanOrEqual(width);
      previousBottom = box.y + box.height;
    }
  });
}

test("redirects to login, signs in, and authenticates the game connection", async ({ page }) => {
  await page.goto("/");
  await expect(page).toHaveURL(/\/login\?/);
  await expect(page.getByRole("heading", { name: "Sign in to WebGame" })).toBeVisible();
  await expect(page.locator("canvas")).toHaveCount(0);

  const anonymousNegotiation = await page.request.post("/hubs/app/negotiate?negotiateVersion=1");
  expect(anonymousNegotiation.status()).toBe(401);

  await page.getByLabel("Username").fill("player");
  await page.getByLabel("Password").fill("webgame-test-password");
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
  await page.getByLabel("Password").fill("webgame-test-password");
  await page.getByRole("button", { name: "Sign in" }).click();

  await expect(page).toHaveURL("/login");
  await expect(page.getByRole("alert")).toContainText("Enter a username.");
  expect((await page.request.post("/hubs/app/negotiate?negotiateVersion=1")).status()).toBe(401);
});

test("links to sign-up and rejects mismatched passwords", async ({ page }) => {
  await page.goto("/login");
  await page.getByRole("link", { name: "Sign up" }).click();
  await expect(page.getByRole("heading", { name: "Sign up for WebGame" })).toBeVisible();
  await page.getByLabel("Username").fill("new-player");
  await page.getByLabel("Password", { exact: true }).fill("webgame-test-password");
  await page.getByLabel("Confirm password").fill("different-password");
  await page.getByRole("button", { name: "Sign up" }).click();
  await expect(page).toHaveURL("/signup");
  await expect(page.getByRole("alert")).toContainText("The passwords do not match.");
  await expect(page.getByLabel("Password", { exact: true })).toBeEmpty();
  await expect(page.getByLabel("Confirm password")).toBeEmpty();
});
