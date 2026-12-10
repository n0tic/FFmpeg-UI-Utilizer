const { test, expect, chromium } = require("@playwright/test");
const http = require("node:http");
const path = require("node:path");
const { once } = require("node:events");

async function listen(server, port) {
  const ready = once(server, "listening");
  server.listen(port, "127.0.0.1");
  await ready;
}

test("passes authenticated HLS quality to both download and preview", async () => {
  const playlist = [
    "#EXTM3U",
    "#EXT-X-STREAM-INF:BANDWIDTH=400000,RESOLUTION=640x360",
    "360.m3u8",
    "#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=1280x720",
    "720.m3u8",
  ].join("\n");
  const source = http.createServer((request, response) => {
    if (request.url === "/") {
      response.writeHead(200, {
        "Content-Type": "text/html",
        "Set-Cookie": "testSession=fixture; Path=/; HttpOnly",
      });
      return response.end("<title>HLS fixture</title>");
    }

    if (
      request.headers.authorization !== "Bearer fixture" ||
      !request.headers.cookie?.includes("testSession=fixture")
    )
      return response.writeHead(403).end();

    response.writeHead(200, {
      "Content-Type": "application/vnd.apple.mpegurl",
    });
    response.end(playlist);
  });
  const submissions = [];
  const companion = http.createServer((request, response) => {
    const url = new URL(request.url, "http://127.0.0.1");
    response.setHeader(
      "Access-Control-Allow-Origin",
      request.headers.origin || "*",
    );
    response.setHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
    response.setHeader(
      "Access-Control-Allow-Headers",
      request.headers["access-control-request-headers"] || "",
    );
    response.setHeader("Access-Control-Allow-Private-Network", "true");
    if (request.method === "OPTIONS") return response.writeHead(204).end();
    if (url.pathname === "/health") {
      response.writeHead(200, { "Content-Type": "application/json" });
      return response.end(
        JSON.stringify({
          app: "ffmpeg-utilizer",
          protocolVersion: 1,
          hlsQuality: true,
          requestContext: true,
          mediaCredentials: true,
        }),
      );
    }
    submissions.push({
      path: url.pathname,
      program: url.searchParams.get("program"),
      mediaUrl: url.searchParams.get("addURL") || url.searchParams.get("url"),
      cookie: decodeURIComponent(
        request.headers["x-ffmpeg-media-cookie"] || "",
      ),
      authorization: decodeURIComponent(
        request.headers["x-ffmpeg-media-authorization"] || "",
      ),
    });
    response.writeHead(202).end();
  });

  let context;
  try {
    await listen(source, 0);
    for (let port = 300; port >= 275 && !companion.listening; port--) {
      try {
        await listen(companion, port);
      } catch (error) {
        if (error.code !== "EADDRINUSE") throw error;
      }
    }
    expect(companion.listening).toBe(true);
    const sourceUrl = `http://127.0.0.1:${source.address().port}`;
    const extensionPath = path.resolve(__dirname, "../..");
    context = await chromium.launchPersistentContext("", {
      headless: false,
      args: [
        `--disable-extensions-except=${extensionPath}`,
        `--load-extension=${extensionPath}`,
      ],
    });
    const worker =
      context.serviceWorkers()[0] ||
      (await context.waitForEvent("serviceworker", { timeout: 5000 }));
    const page = await context.newPage();
    await page.goto(sourceUrl);
    const status = await page.evaluate(async () => {
      const response = await fetch("/master.m3u8", {
        headers: { Authorization: "Bearer fixture" },
      });
      await response.text();
      return response.status;
    });
    expect(status).toBe(200);
    await expect
      .poll(() =>
        worker.evaluate(async () =>
          Object.values(await globalThis.chrome.storage.session.get(null)).some(
            (value) =>
              value?.authorization === "Bearer fixture" &&
              value?.cookie?.includes("testSession=fixture"),
          ),
        ),
      )
      .toBe(true);

    const popup = await context.newPage();
    await popup.goto(
      `chrome-extension://${new URL(worker.url()).host}/popup.html`,
    );
    await page.bringToFront();
    await popup.reload();
    await expect(popup.locator(".video-item")).toHaveCount(1);
    await popup.locator("#portInput").fill(String(companion.address().port));
    await popup
      .getByRole("button", { name: "Choose quality" })
      .click({ timeout: 5000 });
    await popup
      .locator("select[data-quality-index]")
      .selectOption("1", { timeout: 5000 });
    await popup.getByRole("button", { name: "Preview in ffplay" }).click();
    await expect.poll(() => submissions.length).toBe(1);
    await popup.locator('button[data-action="send"]').click();
    await expect.poll(() => submissions.length).toBe(2);
    for (const [index, endpoint] of ["/preview", "/"].entries()) {
      expect(submissions[index]).toEqual({
        path: endpoint,
        program: "1",
        mediaUrl: `${sourceUrl}/master.m3u8`,
        cookie: "testSession=fixture",
        authorization: "Bearer fixture",
      });
    }

    await popup.getByRole("button", { name: "Settings" }).click();
    await popup
      .getByRole("checkbox", {
        name: "Use this site's cookies and authorization",
      })
      .uncheck();
    await popup.getByRole("button", { name: /All/ }).first().click();
    await popup.locator('button[data-action="send"]').click();
    await expect.poll(() => submissions.length).toBe(3);
    expect(submissions[2]).toMatchObject({
      program: "1",
      cookie: "",
      authorization: "",
    });
  } finally {
    await context?.close();
    for (const server of [source, companion]) {
      if (server.listening) {
        await new Promise((resolve) => {
          server.close(resolve);
          server.closeAllConnections();
        });
      }
    }
  }
});
