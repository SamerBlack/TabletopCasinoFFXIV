// Starts the server with time running 10 times as fast, runs a command with its address in CASINO_TEST_SERVER, then stops it
import { spawn } from "node:child_process";
import { start } from "./start.js";

const server = await start(10);
const [command, ...args] = process.argv.slice(2);
const child = spawn(command, args, { stdio: "inherit", env: { ...process.env, CASINO_TEST_SERVER: server.url } });
child.on("exit", async (code) => {
  await server.stop();
  process.exit(code ?? 1);
});
