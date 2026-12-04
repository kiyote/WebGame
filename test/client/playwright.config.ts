import { defineConfig } from "@playwright/test";
import { join, resolve } from "node:path";

const workspaceRoot = resolve(import.meta.dirname, "..", "..");
const clientDirectory = join(workspaceRoot, "src", "client");
const serverProject = join(workspaceRoot, "src", "server", "WebGame.Server.csproj");
const testArtifacts = join(workspaceRoot, "artifacts", "test-client");
const baseURL = "https://localhost:51847";

export default defineConfig({
  testDir: "./e2e",
  fullyParallel: true,
  forbidOnly: Boolean(process.env.CI),
  retries: process.env.CI ? 2 : 0,
  workers: 1,
  reporter: [["list"], ["html", { open: "never" }]],
  use: {
    baseURL,
    ignoreHTTPSErrors: true,
    browserName: "chromium",
    viewport: { width: 960, height: 640 },
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
    launchOptions: {
      args: ["--enable-unsafe-swiftshader", "--use-angle=swiftshader"],
    },
  },
  webServer: {
    env: {
      ASPNETCORE_ENVIRONMENT: "Development",
      Authentication__Provider: "Development",
      Authentication__Development__CredentialsFile: join(workspaceRoot, "test", "server", "testing-credentials.json"),
    },
    command: `npm --prefix "${clientDirectory}" run build && dotnet run --project "${serverProject}" --configuration Release --artifacts-path "${testArtifacts}" --no-launch-profile --urls ${baseURL}`,
    cwd: workspaceRoot,
    url: `${baseURL}/api/health`,
    ignoreHTTPSErrors: true,
    reuseExistingServer: false,
    timeout: 120_000,
  },
});
