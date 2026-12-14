import { expect } from "@playwright/test";
import type { Page } from "@playwright/test";

export async function signIn(page: Page): Promise<void> {
  await page.goto("/login");
  await page.getByLabel("Username").fill("test-player");
  await page.getByLabel("Password").fill("webgame-test-password");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL("/");
}
