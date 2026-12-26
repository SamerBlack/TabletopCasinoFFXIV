import { fileURLToPath } from "node:url";
import { unstable_startWorker } from "wrangler";

// Runs the server on this PC. Give persist a folder to keep games between runs. speedup makes its waiting times shorter.
export async function start(speedup = 1, persist = false) {
  const worker = await unstable_startWorker({
    config: fileURLToPath(new URL("../wrangler.jsonc", import.meta.url)),
    bindings: { SPEEDUP: { type: "plain_text", value: String(speedup) } },
    dev: { server: { hostname: "127.0.0.1", port: 0 }, inspector: false, persist, logLevel: "error" },
  });
  await worker.ready;
  return { url: (await worker.url).origin, stop: () => worker.dispose() };
}
