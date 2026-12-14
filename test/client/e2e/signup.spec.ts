import { expect, test } from "@playwright/test";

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
