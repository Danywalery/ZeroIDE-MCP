// v0.7 collaboration table ("collab", beta) tests for server/server.mjs.
// Several chats at one table are told apart by their `agent` name, exactly as real chats on one token are.
// Covers: off by default, joining with the task each chat was given, merging into a fresh table, blind ideas,
// discussion rounds, voting with a tie the owner breaks, plan and subtasks with held files, review, the restore
// point after a lost context, owner messages, pause, away seats and takeover, wrap-up and closing, the owner routes,
// split work (each member does a part of their own, no votes, no reviews) and «always in touch» (table posts in the
// answers of the other tools, a reminder to report).
// v0.7.1 (C23..C31): fewer steps — an action with wait: true, post with ready: true, a whole plan in one call, compact
// answers and one post in full, a wait that grows for a client that holds long calls and gives up a wait the client
// abandoned, the tray card kept by the table with no tray reminders; honest usage counted over every tool; early
// claim, comment and handoff; requestId; the tables' files closed to read_file; replyTo from the owner.
// C33: the owner reopens a closed table; the earlier members are retired and new chats take their seats.
// Fully isolated like guardian-v05: temp copy of the server, fresh data, free ports, a fake tray, clean environment.
// Run: node tests/collab-v07.mjs   (needs server/node_modules: npm ci --omit=dev)
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import net from "node:net";
import http from "node:http";
import crypto from "node:crypto";
import { spawn, spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, "..");
const serverSrc = path.join(repo, "server", "server.mjs");
const deps = path.join(repo, "server", "node_modules");
if (!fs.existsSync(path.join(deps, "express"))) {
  console.error("server/node_modules is missing: run npm ci --omit=dev in server/");
  process.exit(2);
}

const base = fs.mkdtempSync(path.join(os.tmpdir(), "zeroide-v07-collab-"));
const children = [];
const results = [];
const watchdog = setTimeout(() => {
  console.error("TIMEOUT: the test run took longer than 4 minutes");
  for (const c of children) { try { c.kill(); } catch {} }
  process.exit(3);
}, 240000);

function check(name, ok, detail) {
  results.push({ name, ok: !!ok });
  console.log((ok ? "PASS " : "FAIL ") + name + (ok || detail === undefined ? "" : "  :: " + String(detail).slice(0, 700)));
}
const secret = (prefix) => prefix + crypto.randomBytes(18).toString("hex");
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function freePort() {
  return new Promise((resolve, reject) => {
    const s = net.createServer();
    s.on("error", reject);
    s.listen(0, "127.0.0.1", () => { const { port } = s.address(); s.close(() => resolve(port)); });
  });
}

function cleanEnv(extra) {
  const keep = ["SystemRoot", "windir", "PATH", "PATHEXT", "TEMP", "TMP", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA", "ComSpec", "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE", "OS", "SystemDrive", "ProgramData", "ProgramFiles", "HOME", "LANG", "PSModulePath"];
  const env = {};
  for (const k of keep) if (process.env[k] !== undefined) env[k] = process.env[k];
  return Object.assign(env, extra);
}

function startFakeTray(port) {
  const tray = { approvals: [], messages: [] };
  const srv = http.createServer((req, res) => {
    const chunks = [];
    req.on("data", (d) => chunks.push(d));
    req.on("end", () => {
      let body = {};
      try { body = JSON.parse(Buffer.concat(chunks).toString("utf8") || "{}"); } catch {}
      res.writeHead(200, { "Content-Type": "application/json" });
      if (req.url.startsWith("/approval/request")) { tray.approvals.push(body); res.end(JSON.stringify({ decision: "allow_once" })); return; }
      if (req.url.startsWith("/message/show")) tray.messages.push(body);
      if (req.url.startsWith("/task/show")) (tray.tasks = tray.tasks || []).push(body);
      res.end('{"ok":true}');
    });
  });
  return new Promise((resolve) => srv.listen(port, "127.0.0.1", () => resolve(Object.assign(tray, {
    close: () => new Promise((r) => { if (srv.closeAllConnections) srv.closeAllConnections(); srv.close(() => r()); }),
  }))));
}

async function startServer(name, opts = {}) {
  const dir = path.join(base, name);
  const project = path.join(dir, "project");
  const logs = path.join(dir, "logs");
  fs.mkdirSync(project, { recursive: true });
  fs.mkdirSync(logs, { recursive: true });
  fs.copyFileSync(serverSrc, path.join(dir, "server.mjs"));
  fs.copyFileSync(path.join(path.dirname(serverSrc), "risk-rules.json"), path.join(dir, "risk-rules.json"));
  fs.symlinkSync(deps, path.join(dir, "node_modules"), "junction");
  const token = secret("tok_");
  const control = secret("ctl_");
  fs.writeFileSync(path.join(dir, "config.env"), "MCP_TOKEN=" + token + "\r\n", "utf8");
  if (opts.permissions) fs.writeFileSync(path.join(dir, "permissions.json"), JSON.stringify(opts.permissions, null, 2), "utf8");
  const port = await freePort();
  const trayPort = await freePort();
  const tray = await startFakeTray(trayPort);
  const env = cleanEnv({
    PORT: String(port),
    MCP_HOST: "127.0.0.1",
    MCP_CONFIG_FILE: path.join(dir, "config.env"),
    MCP_LOG_DIR: logs,
    MCP_PERMISSIONS_FILE: path.join(dir, "permissions.json"),
    MCP_TOKENS_FILE: path.join(dir, "tokens.json"),
    MCP_OAUTH_FILE: path.join(dir, "oauth.json"),
    MCP_OAUTH_ENABLED: "0",
    PROJECT_DIR: project,
    TRAY_CONTROL_PORT: String(trayPort),
    TRAY_CONTROL_SECRET: control,
    TRAY_HEARTBEAT_SEC: "120",
    TRAY_HEARTBEAT_MISSES: "100",
    MCP_LANG: "en",
    ...(opts.env || {}),
  });
  let child = spawn(process.execPath, [path.join(dir, "server.mjs")], { cwd: dir, env, stdio: ["ignore", "pipe", "pipe"], windowsHide: true });
  children.push(child);
  let out = "";
  child.stdout.on("data", (d) => { out += d; });
  child.stderr.on("data", (d) => { out += d; });
  const url = "http://127.0.0.1:" + port;
  let up = false;
  for (let i = 0; i < 100 && !up && child.exitCode === null; i++) {
    try { const r = await fetch(url + "/health"); await r.arrayBuffer(); up = r.ok; } catch {}
    if (!up) await sleep(150);
  }
  if (!up) throw new Error(name + ": server did not start. Output: " + out.slice(-800));
  const srv = { dir, url, project, logs, token, tray, output: () => out };
  srv.stop = async () => { try { child.kill(); } catch {} await sleep(250); await tray.close(); };
  // The same server again on the same folder and port, e.g. to load a table file written in an older format.
  srv.restart = async (beforeStart) => {
    try { child.kill(); } catch {}
    await sleep(500);
    if (beforeStart) beforeStart();
    child = spawn(process.execPath, [path.join(dir, "server.mjs")], { cwd: dir, env, stdio: ["ignore", "pipe", "pipe"], windowsHide: true });
    children.push(child);
    child.stdout.on("data", (d) => { out += d; });
    child.stderr.on("data", (d) => { out += d; });
    let back = false;
    for (let i = 0; i < 100 && !back && child.exitCode === null; i++) {
      try { const r = await fetch(url + "/health"); await r.arrayBuffer(); back = r.ok; } catch {}
      if (!back) await sleep(150);
    }
    if (!back) throw new Error(name + ": server did not restart. Output: " + out.slice(-800));
  };
  // One MCP session per chat: requests of one session are answered one after another, like in a real client,
  // so a chat that waits and a chat that posts need sessions of their own.
  srv.newSession = async () => {
    const sess = { url, token };
    const init = await rpc(sess, { jsonrpc: "2.0", id: 1, method: "initialize", params: { protocolVersion: "2025-03-26", capabilities: {}, clientInfo: { name: "collab-v07", version: "1" } } });
    sess.session = init.headers.get("mcp-session-id");
    if (init.status !== 200 || !sess.session) throw new Error(name + ": initialize failed " + init.status + " " + init.text.slice(0, 300));
    await rpc(sess, { jsonrpc: "2.0", method: "notifications/initialized" });
    let nextId = 10;
    sess.call = async (tool, args) => {
      const r = await rpc(sess, { jsonrpc: "2.0", id: nextId++, method: "tools/call", params: { name: tool, arguments: args || {} } });
      const res = r.json && r.json.result;
      const content = (res && Array.isArray(res.content)) ? res.content : [];
      return { status: r.status, isError: !!(res && res.isError), text: content.length ? content.map((c) => c.text || "").join("\n") : r.text };
    };
    sess.list = async () => {
      const r = await rpc(sess, { jsonrpc: "2.0", id: nextId++, method: "tools/list", params: {} });
      return (r.json && r.json.result && r.json.result.tools) || [];
    };
    sess.collab = (agent, args) => sess.call("collab", { ...args, agent });
    return sess;
  };
  const main = await srv.newSession();
  srv.call = main.call; srv.list = main.list; srv.collab = main.collab;
  srv.owner = async (route, body, method = "POST", withSecret = true) => {
    const headers = { "Content-Type": "application/json" };
    if (withSecret) headers["X-ZeroIDE-Control"] = control;
    const r = await fetch(url + "/local/collab/" + route, { method, headers, body: method === "POST" ? JSON.stringify(body || {}) : undefined });
    let json = null; try { json = await r.json(); } catch {}
    return { status: r.status, json };
  };
  srv.state = async (table) => (await srv.owner("state" + (table ? "?table=" + encodeURIComponent(table) : ""), null, "GET")).json;
  srv.status = async () => { const r = await fetch(url + "/local/status", { headers: { "X-ZeroIDE-Control": control } }); return r.json(); };
  srv.local = async (route, body) => {
    const r = await fetch(url + route, { method: "POST", headers: { "Content-Type": "application/json", "X-ZeroIDE-Control": control }, body: JSON.stringify(body || {}) });
    let json = null; try { json = await r.json(); } catch {}
    return { status: r.status, json };
  };
  return srv;
}

async function rpc(srv, body) {
  const headers = { "Content-Type": "application/json", Accept: "application/json, text/event-stream", Authorization: "Bearer " + srv.token };
  if (srv.session) headers["mcp-session-id"] = srv.session;
  const r = await fetch(srv.url + "/mcp", { method: "POST", headers, body: JSON.stringify(body) });
  const text = await r.text();
  let json = null;
  try {
    if ((r.headers.get("content-type") || "").includes("text/event-stream")) {
      const data = text.split(/\r?\n/).filter((l) => l.startsWith("data:")).map((l) => l.slice(5).trim()).filter(Boolean);
      json = data.length ? JSON.parse(data[data.length - 1]) : null;
    } else if (text) json = JSON.parse(text);
  } catch {}
  return { status: r.status, headers: r.headers, text, json };
}

const ALLOW = { version: 1, tools: { collab: { mode: "allow" }, write_file: { mode: "allow" } } };
const nextOf = (text) => (String(text).match(/next: ([\s\S]*)$/) || ["", ""])[1];

async function main() {
  // ---------------------------------------------------------------- C0 off by default
  {
    const s = await startServer("c0-off");
    const tools = await s.list();
    const collab = tools.find((t) => t.name === "collab");
    check("C0 tools/list has collab (22 tools) with the opt-in rule in its description", tools.length === 22 && !!collab && /ONLY when the user's message asks for collaboration mode/.test(collab.description || ""), tools.length + " tools");
    const r = await s.collab("Claude", { action: "join", brief: "Build a landing page" });
    check("C0 collab is off by default: COLLAB_OFF, nothing created", r.isError && /COLLAB_OFF/.test(r.text) && !fs.existsSync(path.join(s.logs, "collab")), r.text);
    await s.stop();
  }

  // ---------------------------------------------------------------- C1..C14 one table from start to end
  {
    const s = await startServer("c1-main", { permissions: ALLOW });
    const noBrief = await s.collab("Claude", { action: "join" });
    check("C1 join without the task the chat was given is refused (BRIEF_REQUIRED)", noBrief.isError && /BRIEF_REQUIRED/.test(noBrief.text), noBrief.text);

    const a = await s.collab("Claude", { action: "join", brief: "Build a landing page for the course. You are the designer.", model: "Claude Opus" });
    check("C2 the first chat opens a table, posts its task and waits for a second member", !a.isError && /you sit at the table as @claude/.test(a.text) && /Gathering/.test(a.text) && /Task of @claude \(you\): Build a landing page/.test(a.text) && /Waiting for: 1 more member/.test(nextOf(a.text)), a.text);

    const b = await s.collab("GPT", { action: "join", brief: "Build a landing page for the course." });
    const st1 = await s.state();
    const tableId = st1 && st1.tables && st1.tables[0] && st1.tables[0].id;
    check("C3 a second chat without a code joins the fresh table, sees both tasks, and the table moves to Ideas", !b.isError && /as @gpt/.test(b.text) && /Task of @claude: Build a landing page/.test(b.text) && st1.openCount === 1 && st1.tables[0].phase === "ideas" && /Write your approach blind/.test(nextOf(b.text)), b.text + " :: " + JSON.stringify(st1).slice(0, 300));

    const ia = await s.collab("Claude", { action: "idea", text: "Approach A: a single static page, hero + program + signup form. Risk: form backend." });
    const peek = await s.collab("GPT", { action: "read" });
    const stHidden = await s.state(tableId);
    check("C4 an idea stays hidden from the other members until everyone has written, while the owner sees it at once", !ia.isError && /handed in/.test(ia.text) && !/Approach A/.test(peek.text) && /Ideas handed in: @claude/.test(peek.text) && stHidden.table.ideas.claude && /Approach A/.test(stHidden.table.ideas.claude.text || "") && stHidden.table.revealed === false, peek.text + " :: " + JSON.stringify(stHidden.table.ideas));
    const early = await s.collab("GPT", { action: "post", type: "critique", text: "I think A is weak" });
    check("C4 critique before the ideas open is refused (IDEAS_ARE_BLIND)", early.isError && /IDEAS_ARE_BLIND/.test(early.text), early.text);

    const ib = await s.collab("GPT", { action: "idea", text: "Approach B: a page builder template with a CMS. Risk: heavier, slower to load." });
    const ra = await s.collab("Claude", { action: "read" });
    check("C5 when the last idea is in, all ideas open together as options I1/I2 and the discussion starts", !ib.isError && /#\d+ \S+ @gpt \[IDEA\] \{I2\}: Approach B/.test(ra.text) && /I1 @claude: Approach A/.test(ra.text) && /Discussion 1\/2/.test(ra.text), ra.text);

    const ideaSeq = ((await s.state(tableId)).table.posts.find((p) => p.type === "idea" && p.from === "claude") || {}).seq;
    const claudeChat = await s.newSession();
    const pending = claudeChat.collab("Claude", { action: "wait", waitTimeoutMs: 5000 });
    await sleep(400);
    await s.collab("GPT", { action: "post", type: "critique", text: "@claude A has no CMS, editors will need us for every change.", replyTo: ideaSeq });
    const woke = await pending;
    check("C6 a waiting member wakes as soon as someone answers it, with the post in the answer", !woke.isError && /New at the table/.test(woke.text) && /CRITIQUE/.test(woke.text) && /editors will need us/.test(woke.text), woke.text);
    await s.collab("GPT", { action: "read" });
    const quiet = await s.collab("GPT", { action: "wait", waitTimeoutMs: 300 });
    check("C6 a wait with nothing new returns a keepalive that says whom the table waits for", !quiet.isError && /Nothing new yet/.test(quiet.text) && /Waiting for: @claude/.test(quiet.text), quiet.text);

    const critiqueSeq = ((await s.state(tableId)).table.posts.find((p) => p.type === "critique" && p.from === "gpt") || {}).seq;
    await s.collab("Claude", { action: "post", type: "answer", text: "Fair: a JSON file with the program fixes it without a CMS.", replyTo: critiqueSeq });
    const round2 = await s.collab("GPT", { action: "read" });
    check("C7 when everyone has spoken, round 2 starts", /Round 2 of 2/.test(round2.text) && /Discussion 2\/2/.test(round2.text), round2.text);
    await s.collab("Claude", { action: "ready" });
    const toVote = await s.collab("GPT", { action: "ready" });
    check("C7 when everyone is ready, the Decision phase asks for a ranked vote", /Decision/.test(toVote.text) && /choice: \["I1", "I2"\]/.test(nextOf(toVote.text)), toVote.text);

    await s.collab("Claude", { action: "vote", choice: ["I1", "I2"] });
    const tie = await s.collab("GPT", { action: "vote", choice: ["I2", "I1"] });
    const stTie = await s.state(tableId);
    check("C8 a tie goes to the owner and the members are told to wait", /Tie: the owner decides between I1, I2/.test(nextOf(tie.text)) && stTie.table.pendingOwner && stTie.table.pendingOwner.options.join() === "I1,I2", tie.text);
    const decided = await s.owner("decide", { table: tableId, option: "I2", text: "Keep it light: no CMS, a JSON file." });
    const planA = await s.collab("Claude", { action: "read" });
    check("C8 the owner's decision is recorded and the table moves to Plan", decided.status === 200 && /Decision D1 \(owner\): Approach B/.test(planA.text) && /Owner: Keep it light/.test(planA.text) && /Plan/.test(planA.text), JSON.stringify(decided.json) + " :: " + planA.text);

    const page = path.join(s.project, "index.html");
    const css = path.join(s.project, "style.css");
    const t1 = await s.collab("Claude", { action: "task", op: "add", title: "Page markup", detail: "hero, program, signup", files: [page] });
    const t2 = await s.collab("GPT", { action: "task", op: "add", title: "Styles", files: [css], deps: ["T1"] });
    check("C9 members add subtasks with files and dependencies", /OK: T1/.test(t1.text) && /OK: T2/.test(t2.text), t1.text + " :: " + t2.text);
    const early2 = await s.collab("Claude", { action: "task", op: "claim", id: "T1" });
    check("C9 subtasks are not taken before the plan is agreed (NOT_WORK_YET)", early2.isError && /NOT_WORK_YET/.test(early2.text), early2.text);
    await s.collab("Claude", { action: "ready" });
    const work = await s.collab("GPT", { action: "ready" });
    check("C9 when everyone accepts the plan, Work starts and the next step names a free subtask", /Work/.test(work.text) && /claim", id: "T1"/.test(nextOf(work.text)), work.text);

    const blocked = await s.collab("GPT", { action: "task", op: "claim", id: "T2" });
    const claimA = await s.collab("Claude", { action: "task", op: "claim", id: "T1" });
    const taken = await s.collab("GPT", { action: "task", op: "claim", id: "T1" });
    check("C10 a subtask waits for its dependencies, is taken once, and the taker is told to record progress", blocked.isError && /TASK_BLOCKED/.test(blocked.text) && !claimA.isError && /Work on T1/.test(nextOf(claimA.text)) && taken.isError && /TASK_TAKEN/.test(taken.text), blocked.text + " :: " + claimA.text + " :: " + taken.text);
    const foreign = await s.call("write_file", { path: page, content: "<h1>gpt</h1>", agent: "GPT" });
    const own = await s.call("write_file", { path: page, content: "<h1>course</h1>", agent: "Claude" });
    check("C10 the files of a taken subtask are writable only by its taker (COLLAB_FILE_TAKEN for the others)", foreign.isError && /COLLAB_FILE_TAKEN/.test(foreign.text) && /@claude/.test(foreign.text) && !own.isError && fs.readFileSync(page, "utf8").includes("course"), foreign.text + " :: " + own.text);

    await s.collab("Claude", { action: "task", op: "update", id: "T1", text: "hero and program done; signup form left" });
    const back = await s.collab("Claude", { action: "join" });
    check("C11 a chat that lost its context joins again and gets its seat, subtask and restore point back", !back.isError && /back at your seat @claude/.test(back.text) && /Your role card: @claude · your subtasks: T1 \(in progress\): hero and program done/.test(back.text), back.text);

    const sub1 = await s.collab("Claude", { action: "task", op: "submit", id: "T1", text: "index.html: hero, program, signup form" });
    const self = await s.collab("Claude", { action: "task", op: "review", id: "T1", verdict: "approve" });
    const rev = await s.collab("GPT", { action: "task", op: "review", id: "T1", verdict: "approve", text: "looks right" });
    const freed = await s.call("write_file", { path: page, content: "<h1>course</h1><!-- gpt -->", agent: "GPT" });
    check("C12 a subtask is reviewed by another member; once accepted its files are free again", !sub1.isError && self.isError && /OWN_TASK/.test(self.text) && /OK: T1 — done/.test(rev.text) && !freed.isError, self.text + " :: " + rev.text + " :: " + freed.text);
    await s.collab("GPT", { action: "task", op: "claim", id: "T2" });
    await s.collab("GPT", { action: "task", op: "submit", id: "T2", text: "style.css" });
    const noReason = await s.collab("Claude", { action: "task", op: "review", id: "T2", verdict: "changes" });
    await s.collab("Claude", { action: "task", op: "review", id: "T2", verdict: "changes", text: "the button needs contrast" });
    const fix = await s.collab("GPT", { action: "read" });
    check("C12 «changes» needs a reason and sends the subtask back to its taker", noReason.isError && /EMPTY/.test(noReason.text) && /T2 needs changes: the button needs contrast/.test(fix.text) && /Work on T2/.test(nextOf(fix.text)), fix.text);

    await s.collab("GPT", { action: "read" });
    const gptChat = await s.newSession();
    const ownerWait = gptChat.collab("GPT", { action: "wait", waitTimeoutMs: 5000 });
    await sleep(300);
    const ownerPost = await s.owner("post", { table: tableId, text: "Use the brand colours from brand.md" });
    const heard = await ownerWait;
    check("C13 a message from the owner wakes the members and is marked as the owner's", ownerPost.status === 200 && /OWNER \[FROM THE OWNER\]: Use the brand colours/.test(heard.text), heard.text);

    await s.collab("GPT", { action: "task", op: "submit", id: "T2", text: "style.css with contrast fixed" });
    const allDone = await s.collab("Claude", { action: "task", op: "review", id: "T2", verdict: "approve" });
    const gptWrap = await s.collab("GPT", { action: "read" });
    check("C14 when every subtask is done, Wrap-up starts: the first member writes the summary, the others wait for it", /Write the joint summary/.test(nextOf(allDone.text)) && /Waiting for: a summary/.test(nextOf(gptWrap.text)), allDone.text + " :: " + gptWrap.text);
    await s.collab("Claude", { action: "post", type: "summary", text: "Landing page done: index.html and style.css, light version without CMS." });
    const closeIt = await s.collab("GPT", { action: "ready" });
    const after = await s.collab("Claude", { action: "wait", waitTimeoutMs: 500 });
    const stClosed = await s.state(tableId);
    check("C14 when everyone confirms the summary, the table closes and every member is told to report to the user", /closed/i.test(closeIt.text) && /The table is closed/.test(after.text) && /Tell the user the outcome/.test(nextOf(after.text)) && stClosed.table.status === "closed" && stClosed.table.closedBy === "done", closeIt.text + " :: " + after.text);
    const file = path.join(s.logs, "collab", tableId + ".json");
    check("C14 the table's state lives in its own file under logs/collab", fs.existsSync(file) && JSON.parse(fs.readFileSync(file, "utf8")).summary.startsWith("Landing page done"));

    // ---------------------------------------------------------------- C15 owner's table: code, expected count, lead, away, takeover, pause, close
    const noSecret = await s.owner("create", { title: "x" }, "POST", false);
    check("C15 owner routes need the tray's control secret", noSecret.status === 403);
    const made = await s.owner("create", { title: "Pricing page", task: "Compare three pricing layouts", scenario: "discuss", ideasMode: "lead", expected: 3 });
    const code = made.json && made.json.table && made.json.table.code;
    check("C15 the owner creates a table and gets a join phrase with its code and without the task", made.status === 200 && /^[A-Z2-9]{4}$/.test(code || "") && made.json.joinPrompt.includes("#" + code) && !made.json.joinPrompt.includes("pricing"), JSON.stringify(made.json));
    const j1 = await s.collab("Claude", { action: "join", table: code, brief: "Compare three pricing layouts" });
    const j2 = await s.collab("GPT", { action: "join", table: "#" + code.toLowerCase(), brief: "Compare three pricing layouts" });
    check("C15 with an expected count the table keeps gathering until everyone is in, with no timer", /Gathering/.test(j2.text) && /Waiting for: 1 more member/.test(nextOf(j2.text)) && /Task from the owner: Compare three pricing layouts/.test(j1.text), j2.text);
    const j3 = await s.collab("Gemini", { action: "join", table: code, brief: "Compare three pricing layouts" });
    const notLead = await s.collab("GPT", { action: "idea", text: "my draft" });
    check("C15 in lead mode the first member writes the draft and the others may not", /You lead/.test(nextOf((await s.collab("Claude", { action: "read" })).text)) && notLead.isError && /LEAD_WRITES/.test(notLead.text) && !j3.isError, notLead.text);
    const away = await s.owner("member", { table: code, member: "gpt", status: "away" });
    const take = await s.collab("Mistral", { action: "takeover", member: "gpt" });
    check("C15 another chat takes over a seat the owner marked away and gets its role card", away.status === 200 && !take.isError && /took over the seat @gpt/.test(take.text) && /Your role card: @gpt/.test(take.text), take.text);
    await s.owner("pause", { table: code, paused: true });
    const paused = await s.collab("Claude", { action: "idea", text: "Draft: three cards, middle one highlighted" });
    const pausedRead = await s.collab("Gemini", { action: "read" });
    check("C15 a paused table refuses work and tells everyone to wait", paused.isError && /PAUSED/.test(paused.text) && /paused the table/.test(nextOf(pausedRead.text)), paused.text);
    await s.owner("pause", { table: code, paused: false });
    await s.collab("Claude", { action: "idea", text: "Draft: three cards, middle one highlighted" });
    const disc = await s.collab("Gemini", { action: "read" });
    check("C15 the lead's draft opens the discussion", /Draft: three cards/.test(disc.text) && /Discussion 1\/2/.test(disc.text), disc.text);
    const closed = await s.owner("close", { table: code, text: "Enough for today." });
    const told = await s.collab("Gemini", { action: "wait", waitTimeoutMs: 500 });
    check("C15 the owner closes the table and the members learn it on their next call", closed.status === 200 && /The table is closed\. Enough for today\./.test(told.text), told.text);

    const st = await s.status();
    check("C16 /local/status reports the tables for the tray", st.collab && Array.isArray(st.collab.tables) && st.collab.tables.length === 2 && st.collab.openCount === 0, JSON.stringify(st.collab).slice(0, 300));
    await s.stop();
  }

  // ---------------------------------------------------------------- C17 merging tables and the wrong table
  {
    const s = await startServer("c17-window", { permissions: ALLOW, env: { MCP_COLLAB_MERGE_WINDOW_SEC: "1" } });
    await s.collab("Claude", { action: "join", brief: "Refactor the billing module" });
    await sleep(1300);
    const late = await s.collab("GPT", { action: "join", brief: "Write release notes" });
    check("C17 a chat that comes after the merge window is shown the open tables with their tasks instead of joining blindly", !late.isError && /Open tables:/.test(late.text) && /Refactor the billing module/.test(late.text) && /newTable: true/.test(late.text), late.text);
    const own = await s.collab("GPT", { action: "join", newTable: true, brief: "Write release notes" });
    const st = await s.state();
    check("C17 newTable opens a separate table", !own.isError && st.openCount === 2, JSON.stringify(st).slice(0, 300));
    const left = await s.collab("GPT", { action: "leave", text: "another task" });
    const st2 = await s.state();
    check("C17 leaving a table nobody else sits at closes it", !left.isError && st2.openCount === 1, JSON.stringify(st2).slice(0, 300));
    await s.stop();
  }

  // ---------------------------------------------------------------- C18..C22 split work and «always in touch»
  {
    const s = await startServer("c18-split", { permissions: ALLOW });
    const made = await s.owner("create", { title: "Shop", mode: "split", expected: 2 });
    const code = made.json && made.json.table && made.json.table.code;
    check("C18 the owner opens a split-work table; the phrase for the chats names the mode", made.status === 200 && made.json.table.mode === "split" && made.json.table.scenario === "split" && /«Split work», table #/.test(made.json.joinPrompt), JSON.stringify(made.json));
    await s.collab("Claude", { action: "join", table: code, brief: "Build the shop: backend and frontend" });
    const b = await s.collab("GPT", { action: "join", table: code, brief: "Build the shop: backend and frontend" });
    check("C18 when everyone is in, the table goes straight to Split: no ideas, no vote", !b.isError && /· Split ·/.test(b.text) && /Mode «split work»/.test(b.text) && /claim: true/.test(nextOf(b.text)), b.text);
    const api = path.join(s.project, "api.js");
    const ui = path.join(s.project, "ui.js");
    const early = await s.collab("Claude", { action: "ready" });
    check("C18 ready without a part of one's own is refused (TAKE_A_PART)", early.isError && /TAKE_A_PART/.test(early.text), early.text);
    const pa = await s.collab("Claude", { action: "task", op: "add", title: "Backend API", files: [api], claim: true });
    const pb = await s.collab("GPT", { action: "task", op: "add", title: "Frontend", files: [ui], claim: true });
    const grab = await s.call("write_file", { path: api, content: "x", agent: "GPT" });
    check("C19 a member takes a part at once with add + claim; its files are held from the Split phase on", /OK: T1 — in progress/.test(pa.text) && /OK: T2 — in progress/.test(pb.text) && grab.isError && /COLLAB_FILE_TAKEN/.test(grab.text), pa.text + " :: " + pb.text + " :: " + grab.text);
    await s.collab("Claude", { action: "ready" });
    const work = await s.collab("GPT", { action: "ready" });
    check("C19 when everyone has a part and is ready, Work starts: do the part your own way and stay in touch", /· Work ·/.test(work.text) && /your own way/.test(nextOf(work.text)) && /op: "update", id: "T2"/.test(nextOf(work.text)), work.text);

    await s.collab("GPT", { action: "post", type: "question", to: "claude", text: "What does GET /api/items return?" });
    const w1 = await s.call("write_file", { path: api, content: "export const items = [];", agent: "Claude" });
    const w2 = await s.call("write_file", { path: api, content: "export const items = [1];", agent: "Claude" });
    check("C20 a member busy with other tools hears the table: a question to it comes in the answer of write_file, once", !w1.isError && /💬 \[TABLE #/.test(w1.text) && /What does GET \/api\/items return\?/.test(w1.text) && /type: "answer", replyTo: \d+/.test(w1.text) && !/What does GET/.test(w2.text), w1.text + " :: " + w2.text);
    const still = await s.collab("Claude", { action: "read" });
    check("C20 a post shown in another tool's answer is still in collab read", /What does GET \/api\/items return\?/.test(still.text), still.text);
    await s.collab("GPT", { action: "task", op: "update", id: "T2", text: "list page renders the items" });
    const w3 = await s.call("write_file", { path: api, content: "export const items = [2];", agent: "Claude" });
    check("C20 in split work the progress of the others reaches a member in its other tools too", /\[PROGRESS\]/.test(w3.text) && /list page renders the items/.test(w3.text), w3.text);

    let reminded = "";
    for (let i = 0; i < 14 && !reminded; i++) {
      const r = await s.call("write_file", { path: api, content: "export const v = " + i + ";", agent: "Claude" });
      if (/📌 \[TABLE #/.test(r.text)) reminded = r.text;
    }
    check("C21 a member who works long without a word to the table is reminded to report its progress", /op: "update", id: "T1"/.test(reminded), reminded.slice(-500));

    const subA = await s.collab("Claude", { action: "task", op: "submit", id: "T1", text: "api.js: GET /api/items" });
    const stA = await s.state(code);
    const freeNow = await s.call("write_file", { path: api, content: "export const items = [3];", agent: "GPT" });
    check("C21 in split work a part is done once its author hands it in, with no review; its files are free again", /OK: T1 — done/.test(subA.text) && stA.table.tasks.find((x) => x.id === "T1").status === "done" && !freeNow.isError && /Your parts are done/.test(nextOf(subA.text)), subA.text + " :: " + freeNow.text);
    await s.collab("GPT", { action: "task", op: "submit", id: "T2", text: "ui.js: list page" });
    const wrap = await s.collab("Claude", { action: "read" });
    check("C21 when every part is done, Wrap-up starts", /Wrap-up/.test(wrap.text) && /Write the joint summary/.test(nextOf(wrap.text)), wrap.text);
    const stOwner = await s.state(code);
    check("C22 the owner's state carries the mode and the parts", stOwner.table.mode === "split" && stOwner.table.phases.join() === "gather,split,work,wrapup" && stOwner.table.tasks.length === 2, JSON.stringify(stOwner.table.phases));
    const own = await s.collab("Gemini", { action: "join", newTable: true, mode: "split", brief: "Write the docs" });
    const sum = await s.state();
    check("C22 a chat can open a split-work table itself (join with mode split)", !own.isError && sum.tables.some((x) => x.mode === "split" && x.status === "open" && x.members.some((m) => m.handle === "gemini")), JSON.stringify(sum).slice(0, 400));
    await s.stop();
  }

  // ---------------------------------------------------------------- C23..C31 fewer steps, honest usage, handoff
  {
    // The pulse is longer than the pauses below, so a member waiting with wait: true is still waiting when the others act.
    const s = await startServer("c23-steps", { permissions: ALLOW, env: { MCP_COLLAB_PULSE_MS: "800", MCP_COLLAB_PULSE_MAX_MS: "3200", MCP_COLLAB_QUIET_SEC: "2" } });
    const created = await s.owner("create", { title: "CLI", task: "Owner task: build a small CLI tool.", scenario: "full", ideasMode: "full", expected: 2, maxRounds: 1 });
    const code = created.json.table.code;
    const A = await s.newSession(), B = await s.newSession();
    const ja = await A.collab("Claude", { action: "join", table: code, brief: "Build a CLI tool. Утилита командной строки." });
    const jb = await B.collab("GPT", { action: "join", table: code, brief: "Build a CLI tool." });
    check("C23 join gives the whole state once and tells how to save steps (wait: true, ready: true, a whole plan, the card kept by the table)", /Task from the owner: Owner task/.test(ja.text) && /wait: true/.test(jb.text) && /tasks: \[/.test(jb.text) && /task_status and user_message are not needed/.test(jb.text), jb.text);

    // A wait returns at once when there is something the member has not read yet, so each member reads first.
    await A.collab("Claude", { action: "read" });
    const pendA = A.collab("Claude", { action: "idea", text: "Idea A: argparse, one file. " + "x".repeat(3600) + " END-OF-A", wait: true });
    await sleep(300);
    const ib = await B.collab("GPT", { action: "idea", text: "Idea B: click with plugins.", wait: true });
    const ia = await pendA;
    check("C24 an action with wait: true waits in the same call: the first idea wakes when the ideas open", /handed in/.test(ia.text) && /New at the table/.test(ia.text) && /Ideas are open/.test(ia.text) && /handed in|posted/.test(ib.text) && /Round 1 of 1/.test(nextOf(ib.text)), ia.text.slice(0, 400) + " :: " + ib.text.slice(0, 400));
    const rb = await B.collab("GPT", { action: "read" });
    const hint = /more chars: collab\(\{ action: "read", post: (\d+) \}\)/.exec(rb.text);
    const one = hint ? await B.collab("GPT", { action: "read", post: Number(hint[1]) }) : { text: "" };
    const fullRead = await B.collab("GPT", { action: "read", full: true });
    check("C24 read is compact (no owner's task again); a cut post says how to read it and read post: N gives it whole", !/Task from the owner/.test(rb.text) && !!hint && /END-OF-A/.test(one.text) && !/END-OF-A/.test(rb.text) && /Task from the owner/.test(fullRead.text), rb.text.slice(0, 500) + " :: " + one.text.slice(-200));

    const pendB = B.collab("GPT", { action: "post", type: "critique", text: "A is simpler to ship.", ready: true, wait: true });
    await sleep(300);
    const pa = await A.collab("Claude", { action: "post", type: "agree", text: "Agreed, A.", ready: true });
    const wb = await pendB;
    check("C25 post with ready: true says everything at once: when all did, the vote starts and the waiting member wakes", /You are also ready/.test(pa.text) && /Decision/.test(pa.text) && /New at the table/.test(wb.text) && /Phase: Decision/.test(wb.text), pa.text.slice(0, 300) + " :: " + wb.text.slice(0, 400));

    const backlog = A.collab("Claude", { action: "vote", choice: ["I1", "I2"], wait: true });
    const bl = await backlog;
    check("C26 a wait: true action with posts the member has not read yet returns them at once", /New at the table/.test(bl.text) && /Phase: Decision/.test(bl.text), bl.text.slice(0, 300));
    await A.collab("Claude", { action: "read" });
    const pendV = A.collab("Claude", { action: "wait" });
    await sleep(300);
    await B.collab("GPT", { action: "vote", choice: ["I1", "I2"] });
    const va = await pendV;
    check("C26 a waiting member wakes with the decision in full, and the next answer shows it only by name", /New at the table/.test(va.text) && /Decision D1 \(vote\): Idea A: argparse/.test(va.text) && /END-OF-A/.test(va.text) && /Plan/.test(va.text), va.text.slice(0, 500));

    const fileA = path.join(s.project, "cli.py"), fileB = path.join(s.project, "README.md");
    const plan = await A.collab("Claude", { action: "task", op: "add", tasks: [{ title: "CLI core", files: [fileA] }, { title: "Docs", files: [fileB], deps: ["#1"] }] });
    const rv = await A.collab("Claude", { action: "read" }); // @claude has seen D1 in full when its vote woke up
    const stP = await s.state(code);
    check("C27 a whole plan in one call (tasks: [...], deps by position); a compact read names the old decision only", /OK: added T1, T2/.test(plan.text) && stP.table.tasks.length === 2 && stP.table.tasks[1].deps.join() === "T1" && /Decision D1 \(vote\): Idea A: argparse, one file\./.test(rv.text) && !/END-OF-A/.test(rv.text), plan.text + " :: " + rv.text.slice(0, 400));
    const noTitle = await A.collab("Claude", { action: "task", op: "add", tasks: [{ title: "Tests" }, { title: "" }] });
    const forward = await A.collab("Claude", { action: "task", op: "add", tasks: [{ title: "Packaging", deps: ["#2"] }, { title: "Release" }] });
    const ghost = await A.collab("Claude", { action: "task", op: "add", title: "Lint", deps: ["T9"] });
    const stBad = await s.state(code);
    check("C27 a bad plan is refused whole: an item without a title, a #N that is not earlier, a dependency that does not exist — nothing is added", noTitle.isError && /EMPTY/.test(noTitle.text) && forward.isError && /BAD_DEPS/.test(forward.text) && ghost.isError && /BAD_DEPS/.test(ghost.text) && stBad.table.tasks.length === 2, noTitle.text + " :: " + forward.text + " :: " + ghost.text);
    await A.collab("Claude", { action: "ready" });
    await B.collab("GPT", { action: "ready" });

    const blocked = await B.collab("GPT", { action: "task", op: "claim", id: "T2" });
    const earlyClaim = await B.collab("GPT", { action: "task", op: "claim", id: "T2", early: true });
    await A.collab("Claude", { action: "task", op: "claim", id: "T1" });
    const earlySubmit = await B.collab("GPT", { action: "task", op: "submit", id: "T2", text: "README written" });
    check("C28 a blocked subtask can be taken early and worked on, but handed in only once its dependency is done", blocked.isError && /TASK_BLOCKED/.test(blocked.text) && /early: true/.test(blocked.text) && !earlyClaim.isError && /taken early/.test(earlyClaim.text) && earlySubmit.isError && /TASK_BLOCKED/.test(earlySubmit.text), blocked.text + " :: " + earlyClaim.text + " :: " + earlySubmit.text);

    await A.collab("Claude", { action: "task", op: "update", id: "T1", text: "parser done, commands left" });
    await B.collab("GPT", { action: "task", op: "comment", id: "T1", text: "keep --help short" });
    const notQuiet = await B.collab("GPT", { action: "task", op: "handoff", id: "T1" });
    const stC = await s.state(code);
    const tA = stC.table.tasks.find((x) => x.id === "T1");
    const mA = stC.table.members.find((x) => x.handle === "claude");
    check("C29 a comment on someone else's subtask reaches its holder and leaves the holder's restore point alone", Array.isArray(tA.notes) && tA.notes[0].by === "gpt" && /keep --help short/.test(tA.notes[0].text) && /parser done/.test(mA.checkpoint), JSON.stringify(tA.notes) + " :: " + mA.checkpoint);
    await sleep(2600);
    const stQ = await s.state(code);
    await B.collab("GPT", { action: "task", op: "release", id: "T2" });
    const took = await B.collab("GPT", { action: "task", op: "handoff", id: "T1" });
    const stH = await s.state(code);
    const tH = stH.table.tasks.find((x) => x.id === "T1");
    const mB = stH.table.members.find((x) => x.handle === "gpt");
    const writeB = await B.call("write_file", { path: fileA, content: "print('cli')", agent: "GPT" });
    const writeA = await A.call("write_file", { path: fileA, content: "print('old')", agent: "Claude" });
    check("C29 a subtask of a member at work is not taken from them; once the member is quiet, handoff moves owner, files and progress together", notQuiet.isError && /NOT_YOURS/.test(notQuiet.text) && stQ.table.members.find((x) => x.handle === "claude").state === "quiet" && !took.isError && tH.owner === "gpt" && tH.handoffFrom === "claude" && /parser done/.test(mB.checkpoint) && !writeB.isError && writeA.isError && /COLLAB_FILE_TAKEN/.test(writeA.text), notQuiet.text + " :: " + took.text + " :: " + JSON.stringify(tH) + " :: " + writeA.text);

    const w1 = await A.call("write_file", { path: path.join(s.project, "notes.txt"), content: "привет, мир", agent: "Claude" });
    const r1 = await A.collab("Claude", { action: "post", type: "info", text: "status: idle", requestId: "req-1" });
    const r2 = await A.collab("Claude", { action: "post", type: "info", text: "status: idle", requestId: "req-1" });
    await sleep(100);
    const stU = await s.state(code);
    const uA = stU.table.members.find((x) => x.handle === "claude");
    const cards = (s.tray.tasks || []).filter((x) => String(x.title || "").includes("#" + code));
    check("C30 at the table there are no tray reminders: the table keeps the task card in the tray", !/TRAY PROTOCOL/.test(w1.text) && cards.length > 0 && cards.some((x) => /Work/.test(x.current || "")), w1.text.slice(-300) + " :: " + JSON.stringify(cards.slice(-2)));
    check("C30 usage counts every tool's arguments and answers, per kind of character, and says what it leaves out", uA.stats.toolCalls >= 1 && uA.stats.toolsInChars > 0 && uA.stats.toolsOutChars > 0 && uA.stats.calls > 5 && uA.estTokens > 0 && uA.approxTokens === uA.estTokens && stU.table.usageVersion === 2 && stU.table.usageExcludes.includes("reasoning") && !!uA.lastCallAt, JSON.stringify(uA.stats));
    check("C30 a call repeated with the same requestId returns the first answer and posts nothing twice", !r1.isError && /A repeat of an accepted call/.test(r2.text) && stU.table.posts.filter((p) => p.text === "status: idle").length === 1, r2.text);
    await A.collab("Claude", { action: "read" });
    const A2 = await s.newSession();
    const firstHeld = A.collab("Claude", { action: "post", type: "info", text: "status: waiting", requestId: "req-2", wait: true });
    await sleep(200);
    const repeatHeld = await A2.collab("Claude", { action: "post", type: "info", text: "status: waiting", requestId: "req-2", wait: true });
    await firstHeld;
    const stRq = await s.state(code);
    check("C30 a repeat that comes while the first call with the same requestId still waits does nothing twice", /still running/.test(repeatHeld.text) && stRq.table.posts.filter((p) => p.text === "status: waiting").length === 1, repeatHeld.text);
    check("C30 estTokens is a whole number for the tray, the fraction is kept apart", Number.isInteger(uA.stats.estTokens) && typeof uA.stats.estTokensExact === "number" && stU.table.quietAfterSec === 2, JSON.stringify(uA.stats) + " :: " + stU.table.quietAfterSec);
    const tableFile = path.join(s.logs, "collab", stU.table.id + ".json");
    const peekFile = await A.call("read_file", { path: tableFile, agent: "Claude" });
    check("C30 a table's own file is closed to read_file: blind ideas and votes are read only through collab", fs.existsSync(tableFile) && peekFile.isError && /PROTECTED_PATH/.test(peekFile.text) && /collaboration table/.test(peekFile.text), peekFile.text.slice(0, 300));
    const ownerReply = await s.owner("post", { table: code, text: "Looks good", replyTo: tH ? stU.table.posts[stU.table.posts.length - 1].seq : 0 });
    const stR = await s.state(code);
    check("C30 the owner can answer a post (replyTo) from the tray", ownerReply.status === 200 && stR.table.posts[stR.table.posts.length - 1].type === "owner" && stR.table.posts[stR.table.posts.length - 1].replyTo > 0, JSON.stringify(stR.table.posts.slice(-1)));

    await B.collab("GPT", { action: "read" });
    const timeWait = async (sess) => { const t0 = Date.now(); const r = await sess.collab("GPT", { action: "wait" }); return { ms: Date.now() - t0, r }; };
    const p1 = await timeWait(B), p2 = await timeWait(B), p3 = await timeWait(B);
    check("C31 an empty wait is one line, and a client that keeps getting long answers gets longer pulses (up to the cap)", /^Nothing new yet\. next: /.test(p1.r.text) && p1.ms < 1500 && p2.ms >= 1400 && p3.ms >= 2900 && p3.ms < 5000, [p1.ms, p2.ms, p3.ms].join(", ") + " :: " + p1.r.text);
    const B2 = await s.newSession();
    const t0 = Date.now();
    const held = B.collab("GPT", { action: "wait" }).then((r) => ({ r, ms: Date.now() - t0 }));
    await sleep(150);
    const second = B2.collab("GPT", { action: "wait", waitTimeoutMs: 300 });
    const h = await held;
    await second;
    check("C31 a wait the client gave up (it called wait again) ends at once instead of holding", h.ms < 900 && /Nothing new yet/.test(h.r.text), h.ms + " :: " + h.r.text);
    console.log(`INFO C23..C31: collab calls — @claude ${uA.stats.calls}, @gpt ${(stU.table.members.find((x) => x.handle === "gpt").stats || {}).calls} for join → ideas → discussion → vote → plan → work`);
    await s.stop();
  }

  // ---------------------------------------------------------------- C32 a table written before the new counting
  {
    const s = await startServer("c32-migrate", { permissions: ALLOW });
    const A = await s.newSession();
    await A.collab("Claude", { action: "join", newTable: true, brief: "Old table" });
    const id = (await s.state()).tables[0].id;
    const file = path.join(s.logs, "collab", id + ".json");
    await sleep(1800);
    await s.restart(() => {
      const t = JSON.parse(fs.readFileSync(file, "utf8"));
      for (const m of Object.values(t.members)) { m.stats = { calls: 3, posts: 1, chars: 400 }; delete m.lastCallAt; }
      delete t.usageVersion; delete t.quietAfterSec;
      fs.writeFileSync(file, JSON.stringify(t), "utf8");
    });
    const A2 = await s.newSession();
    await A2.collab("Claude", { action: "read" });
    const st1 = (await s.state(id)).table.members[0].stats;
    await A2.collab("Claude", { action: "read" });
    const st2 = (await s.state(id)).table.members[0].stats;
    // English answers and ASCII arguments: the new part is ≈ its characters / 4 (a few «·» and «» count a little more).
    // Counting the old volume twice would put the estimate a whole new part (≈100 tokens) higher.
    const near = (a, b) => Math.abs(a - b) <= 2 + 0.05 * Math.abs(b - 100);
    check("C32 an old table's volume is carried over once, before the call is added, and marked partial", st1.legacyChars === 400 && st1.estPartial === true && !!st1.estSince && st1.chars > 400 && near(st1.estTokens, Math.round(100 + (st1.chars - 400) / 4)) && st2.legacyChars === 400 && near(st2.estTokens, Math.round(100 + (st2.chars - 400) / 4)), JSON.stringify(st1) + " :: " + JSON.stringify(st2));
    await s.stop();
  }

  // ---------------------------------------------------------------- C33 the owner reopens a closed table
  {
    const s = await startServer("c33-reopen", { permissions: ALLOW });
    const made = await s.owner("create", { title: "Refactor", task: "Refactor the code", mode: "split" });
    const id = made.json.table.id, code = made.json.table.code;
    await s.collab("agent-1", { action: "join", table: code, brief: "Refactor the code" });
    await s.collab("agent-2", { action: "join", table: code, brief: "Refactor the code" });
    await s.collab("agent-1", { action: "task", op: "add", title: "Server", claim: true });
    await s.collab("agent-2", { action: "task", op: "add", title: "Tray", claim: true });
    await s.collab("agent-1", { action: "ready" });
    await s.collab("agent-2", { action: "ready" });
    await s.collab("agent-1", { action: "task", op: "submit", id: "T1", text: "server.mjs tidied" });
    await s.collab("agent-1", { action: "post", type: "summary", text: "Server done; the tray part and the report are left." });
    const notClosed = await s.owner("reopen", { table: id });
    await s.owner("close", { table: id, text: "The PC rebooted." });
    const re = await s.owner("reopen", { table: id, text: "Finish the tray part and the report." });
    const st = (await s.state(id)).table;
    const mem = (h) => st.members.find((x) => x.handle === h);
    const t1 = st.tasks.find((x) => x.id === "T1"), t2 = st.tasks.find((x) => x.id === "T2");
    const last = st.posts[st.posts.length - 1];
    check("C33 the owner reopens a closed table (and only a closed one): it gathers again, the earlier members are retired", notClosed.status === 409 && notClosed.json.error === "NOT_CLOSED" && re.status === 200 && st.status === "open" && st.phase === "gather" && mem("agent-1").retired === true && mem("agent-1").status === "left" && mem("agent-2").retired === true && st.reopens.length === 1 && st.reopens[0].closedBy === "owner" && /Server done/.test(st.reopens[0].summary) && st.summary === "", JSON.stringify({ notClosed, re: re.json, phase: st.phase, members: st.members.map((m) => [m.handle, m.status, m.retired]), reopens: st.reopens }));
    check("C33 done parts stay done, an unfinished part is freed, and the table says who retired and why it reopened", t1.status === "done" && t1.earlierRound === true && t2.status === "open" && !t2.owner && t2.freedFrom === "agent-2" && /reopened table #/.test(last.text) && /@agent-1, @agent-2/.test(last.text) && /Owner: Finish the tray part/.test(last.text), JSON.stringify({ t1, t2, last }));
    const old = await s.collab("agent-2", { action: "read" });
    check("C33 a retired seat is no longer at the table until a chat joins again", old.isError && /NOT_AT_TABLE|SEAT_AWAY/.test(old.text), old.text);
    // A chat on another token with the same agent name: agent-2's seat is moved to another key, as if its old chat had used another token.
    const file = path.join(s.logs, "collab", id + ".json");
    await s.restart(() => {
      const t = JSON.parse(fs.readFileSync(file, "utf8"));
      const k = Object.keys(t.members).find((x) => t.members[x].handle === "agent-2");
      t.members["actor_othertoken_agent-2"] = { ...t.members[k], key: "actor_othertoken_agent-2" };
      delete t.members[k];
      fs.writeFileSync(file, JSON.stringify(t), "utf8");
    });
    const C = await s.newSession();
    const j2 = await C.collab("agent-2", { action: "join", table: code, brief: "Refactor the code" });
    const st2 = (await s.state(id)).table;
    const m2 = st2.members.find((x) => x.handle === "agent-2");
    check("C33 a new chat with a retired member's agent name takes that seat (same handle, its role card, fresh usage) and learns the table was reopened", !j2.isError && /in the seat of a retired member/.test(j2.text) && /reopened this table/.test(j2.text) && /Summary of the earlier round: Server done/.test(j2.text) && /Your role card: @agent-2/.test(j2.text) && m2 && !m2.retired && m2.status === "active" && !!m2.prevStats && st2.members.filter((x) => x.handle.startsWith("agent-2")).length === 1 && st2.phase === "gather", j2.text.slice(0, 1500) + " :: " + JSON.stringify(st2.members.map((m) => [m.handle, m.status, m.retired])));
    const j3 = await C.collab("agent-3", { action: "join", table: code, brief: "Refactor the code" });
    const st3 = (await s.state(id)).table;
    check("C33 a chat with another name gets a seat of its own; with two members the reopened table goes back to Split, not to the start", !j3.isError && /you sit at the table as @agent-3\./.test(j3.text) && st3.phase === "split" && !st3.resumePhase && st3.members.length === 3, j3.text.slice(0, 800) + " :: " + st3.phase);
    const j1 = await C.collab("agent-1", { action: "join", table: code, brief: "Refactor the code" });
    const noPart = await C.collab("agent-1", { action: "ready" });
    const claim2 = await C.collab("agent-2", { action: "task", op: "claim", id: "T2" });
    await C.collab("agent-1", { action: "task", op: "add", title: "Report", claim: true });
    await C.collab("agent-3", { action: "task", op: "add", title: "Final check", claim: true });
    for (const h of ["agent-1", "agent-2", "agent-3"]) await C.collab(h, { action: "ready" });
    const st4 = (await s.state(id)).table;
    check("C33 the same agent name on the same token gets its seat back too; a part done in the earlier round is not a part of the rest; then Work starts", !j1.isError && /in the seat of a retired member/.test(j1.text) && noPart.isError && /TAKE_A_PART/.test(noPart.text) && !claim2.isError && st4.phase === "work" && st4.members.every((m) => !m.retired && m.status === "active"), JSON.stringify({ j1: j1.text.slice(0, 300), noPart: noPart.text, claim2: claim2.text, phase: st4.phase }));
    await s.stop();
  }

  // ---------------------------------------------------------------- C34 the owner's task: versions, attachments, past tables
  {
    const s = await startServer("c34-task", { permissions: ALLOW });
    const inc = path.join(s.logs, "collab-files", "incoming");
    fs.mkdirSync(inc, { recursive: true });
    // What the tray does before a request: a copy of the file in incoming/<guid>.blob.
    const put = (bytes) => { const g = crypto.randomBytes(16).toString("hex"); fs.writeFileSync(path.join(inc, g + ".blob"), bytes); return g; };
    const tableFile = (id, name) => path.join(s.logs, "collab-files", id, name);
    const raw = async (sess, args) => {
      const r = await rpc(sess, { jsonrpc: "2.0", id: 9000 + Math.floor(Math.random() * 999), method: "tools/call", params: { name: "collab", arguments: args } });
      return (r.json && r.json.result) || {};
    };
    const png = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64");
    const g1 = put(png), g2 = put(Buffer.from("Привет, стол!\nвторая строка", "utf8"));
    const made = await s.owner("create", { title: "Landing", task: "Build a landing page", attachments: [
      { incoming: g1, name: "screen.png", size: png.length, mime: "image/png", w: 1, h: 1 },
      { incoming: g2, name: "заметки.txt", size: 10, mime: "text/plain" },
    ] });
    const id = made.json && made.json.table && made.json.table.id, code = made.json && made.json.table && made.json.table.code;
    check("C34 a new table takes the owner's attachments: A1 and A2 move from incoming to the table's folder", made.status === 200 && made.json.table.taskRev === 1 && made.json.table.attachments.map((a) => a.id).join() === "A1,A2" && made.json.table.attachments[1].name === "заметки.txt" && fs.existsSync(tableFile(id, "A1.blob")) && fs.existsSync(tableFile(id, "A2.blob")) && !fs.existsSync(path.join(inc, g1 + ".blob")), JSON.stringify(made.json).slice(0, 600));
    const A = await s.newSession(), B = await s.newSession();
    const ja = await A.collab("claude", { action: "join", table: code, brief: "Build a landing page" });
    await B.collab("gpt", { action: "join", table: code, brief: "Build a landing page" });
    check("C34 join shows the owner's attachments and how to open one", /Owner's attachments: A1 screen\.png \(1×1, /.test(ja.text) && /A2 заметки\.txt/.test(ja.text) && /attachment: "A1"/.test(ja.text), ja.text.slice(0, 1500));
    const img = await raw(A, { action: "read", attachment: "a1", agent: "claude" });
    const imgPart = (img.content || []).find((c) => c.type === "image");
    check("C34 a member reads an image attachment as a picture: the very bytes arrive (the id is not case-sensitive)", !img.isError && !!imgPart && imgPart.mimeType === "image/png" && Buffer.from(imgPart.data, "base64").equals(png), JSON.stringify(img).slice(0, 400));
    const imageHint = (img.content || []).filter((c) => c.type === "text").map((c) => c.text).join("\n");
    check("C34 native image reading only hints at on-demand OCR, and exposes no transcript or path", /attachment: "A1", ocr: true/.test(imageHint) && !/--- OCR ---/.test(imageHint) && !imageHint.includes(s.logs));
    const ocrNeedsId = await A.collab("claude", { action: "read", ocr: true });
    const ocrOfText = await A.collab("claude", { action: "read", attachment: "A2", ocr: true });
    check("C34 OCR needs an explicit image attachment; ordinary text is not OCR input", ocrNeedsId.isError && /OCR_NEEDS_ATTACHMENT/.test(ocrNeedsId.text) && ocrOfText.isError && /OCR_NOT_IMAGE/.test(ocrOfText.text));
    const txt = await A.collab("claude", { action: "read", attachment: "A2" });
    check("C34 a text attachment comes back as text, Cyrillic intact, with no path of the PC", !txt.isError && /Привет, стол!\nвторая строка/.test(txt.text) && !txt.text.includes(s.logs), txt.text.slice(0, 400));
    const nope = await A.collab("claude", { action: "read", attachment: "A9" });
    const C = await s.newSession();
    const stranger = await C.collab("intruder", { action: "read", attachment: "A1" });
    const ocrStranger = await C.collab("intruder", { action: "read", attachment: "A1", ocr: true });
    check("C34 OCR preserves the same active table membership check", ocrStranger.isError && /NOT_AT_TABLE/.test(ocrStranger.text));
    check("C34 an unknown attachment and a chat that is not at the table are refused", nope.isError && /NO_ATTACHMENT/.test(nope.text) && stranger.isError && /NOT_AT_TABLE/.test(stranger.text), nope.text + " :: " + stranger.text);

    const before = (await s.state(id)).table;
    const g3 = put(Buffer.from("v2 spec", "utf8"));
    const bad = await s.owner("task", { table: id, task: "x", attachments: [{ incoming: "../../evil" }], expectedTaskRev: 1 });
    const bad2 = await s.owner("task", { table: id, task: "x", attachments: [{ incoming: "0".repeat(32) }], expectedTaskRev: 1 });
    const stale = await s.owner("task", { table: id, task: "Build a landing page with a pricing table", expectedTaskRev: 5 });
    const same = await s.owner("task", { table: id, task: "Build a landing page", expectedTaskRev: 1 });
    const long = await s.owner("task", { table: id, task: "y".repeat(8001), expectedTaskRev: 1 });
    check("C34 a bad or missing incoming file, a stale version, an unchanged task and a too long one are refused", bad.status === 400 && bad.json.error === "BAD_ATTACHMENT" && bad2.status === 400 && bad2.json.error === "BAD_ATTACHMENT" && stale.status === 409 && stale.json.error === "REV_CONFLICT" && stale.json.taskRev === 1 && same.status === 400 && same.json.error === "NOTHING_CHANGED" && long.status === 400 && long.json.error === "TASK_TOO_LONG", JSON.stringify({ bad: bad.json, bad2: bad2.json, stale: stale.json, same: same.json, long: long.json }));
    const rev2 = await s.owner("task", { table: id, task: "Build a landing page with a pricing table", note: "Pricing is a must", attachments: [{ id: "A1" }, { incoming: g3, name: "spec.md", size: 7, mime: "text/markdown" }], expectedTaskRev: 1 });
    const after = (await s.state(id)).table;
    check("C34 the owner changes the task of an open table: v2, v1 kept in taskHistory, A2 dropped and A3 added; phase and posts count stay", rev2.status === 200 && rev2.json.table.taskRev === 2 && after.taskRev === 2 && after.task === "Build a landing page with a pricing table" && after.taskHistory.length === 1 && after.taskHistory[0].rev === 1 && after.taskHistory[0].task === "Build a landing page" && after.taskHistory[0].attachments.map((a) => a.id).join() === "A1,A2" && after.attachments.map((a) => a.id).join() === "A1,A3" && after.phase === before.phase && after.postsCount === before.postsCount && fs.existsSync(tableFile(id, "A3.blob")), JSON.stringify({ rev2: rev2.json, taskRev: after.taskRev, hist: after.taskHistory, att: after.attachments, phase: [before.phase, after.phase] }).slice(0, 900));
    const rb = await B.collab("gpt", { action: "read" });
    const rb2 = await B.collab("gpt", { action: "read" });
    check("C34 every member hears of the change once, and the next step asks to re-read the task", /The owner changed the task \(v2\)\. Re-read/.test(rb.text) && /Pricing is a must/.test(rb.text) && /first re-read it/.test(nextOf(rb.text)) && !/The owner changed the task \(v2\)\. Re-read/.test(rb2.text), rb.text.slice(0, 1500) + " :: " + rb2.text.slice(0, 600));
    const full = await B.collab("gpt", { action: "read", full: true });
    const rb3 = await B.collab("gpt", { action: "read" });
    check("C34 a full read shows the task as v2 with the earlier version, and then the hint is gone", /Task from the owner \(v2, changed \d\d:\d\d\): Build a landing page with a pricing table/.test(full.text) && /earlier task v1 .*: Build a landing page$/m.test(full.text) && !/first re-read it/.test(nextOf(rb3.text)), full.text.slice(0, 1500) + " :: " + nextOf(rb3.text));
    const longPost = await s.owner("post", { table: id, text: "x".repeat(4100) });
    check("C34 an owner post over the limit is cut and the tray is told so", longPost.status === 200 && longPost.json.truncated === true && longPost.json.max === 4000, JSON.stringify(longPost.json));

    await s.owner("close", { table: id, text: "Done for now" });
    const taskClosed = await s.owner("task", { table: id, task: "Another task", expectedTaskRev: 2 });
    const hist = await s.owner("history?limit=5", null, "GET");
    const h0 = hist.json && hist.json.tables && hist.json.tables.find((x) => x.id === id);
    check("C34 a closed table refuses a task change (reopen instead) and is listed under past tables, deleted 30 days after closing", taskClosed.status === 409 && taskClosed.json.error === "NOT_OPEN" && hist.status === 200 && hist.json.keepClosedDays === 30 && !!h0 && h0.status === "closed" && h0.taskRev === 2 && h0.attachmentsCount === 2 && Math.abs(Date.parse(h0.deleteAfter) - Date.parse(h0.closedAt) - 30 * 86400000) < 1000 && /pricing table/.test(h0.taskFirstLine), JSON.stringify(hist.json).slice(0, 700));
    const q = await s.owner("history?q=" + encodeURIComponent("PRICING"), null, "GET");
    const qn = await s.owner("history?q=" + encodeURIComponent("no such words"), null, "GET");
    check("C34 past tables are searched by code, title, task and summary", q.json.tables.some((x) => x.id === id) && qn.json.tables.length === 0, JSON.stringify([q.json.tables.length, qn.json.tables.length]));
    const g4 = put(Buffer.from("FAQ: questions", "utf8"));
    const reo = await s.owner("reopen", { table: id, text: "Add a FAQ", task: "Build a landing page with pricing and a FAQ", attachments: [{ id: "A3" }, { incoming: g4, name: "faq.txt", size: 14, mime: "text/plain" }], expectedTaskRev: 2 });
    const st5 = (await s.state(id)).table;
    check("C34 reopen with a new task is one write: open again, v3 with A3 and A4, v1 and v2 in the history", reo.status === 200 && reo.json.table.taskRev === 3 && st5.status === "open" && st5.taskRev === 3 && st5.task === "Build a landing page with pricing and a FAQ" && st5.attachments.map((a) => a.id).join() === "A3,A4" && st5.taskHistory.map((h) => h.rev).join() === "1,2" && fs.existsSync(tableFile(id, "A4.blob")), JSON.stringify({ reo: reo.json, rev: st5.taskRev, att: (st5.attachments || []).map((a) => a.id), hist: (st5.taskHistory || []).map((h) => h.rev) }));
    // A table file that cannot be written: the change is refused and nothing is left behind, in memory or on disk.
    const file = path.join(s.logs, "collab", id + ".json");
    const g5 = put(Buffer.from("will not stick", "utf8"));
    fs.chmodSync(file, 0o444);
    const failed1 = await s.owner("task", { table: id, task: "This should not stick", attachments: [{ id: "A3" }, { incoming: g5, name: "x.txt", size: 14, mime: "text/plain" }], expectedTaskRev: 3 });
    fs.chmodSync(file, 0o666);
    const st6 = (await s.state(id)).table;
    check("C34 a change the table file cannot take is refused with SAVE_FAILED: the task, the attachments and the copied file stay as they were", failed1.status === 500 && failed1.json.error === "SAVE_FAILED" && st6.taskRev === 3 && st6.task === "Build a landing page with pricing and a FAQ" && st6.attachments.map((a) => a.id).join() === "A3,A4" && fs.existsSync(path.join(inc, g5 + ".blob")) && !fs.existsSync(tableFile(id, "A5.blob")), JSON.stringify({ failed1, rev: st6.taskRev }));
    await s.owner("close", { table: id });
    const staleReopen = await s.owner("reopen", { table: id, expectedTaskRev: 1 });
    const st7 = (await s.state(id)).table;
    check("C34 reopen checks the version the owner saw even with no new task: a stale one is refused and the table stays closed", staleReopen.status === 409 && staleReopen.json.error === "REV_CONFLICT" && staleReopen.json.taskRev === 3 && st7.status === "closed", JSON.stringify(staleReopen.json));
    // The tray chat: a message over 2000 characters is cut and the tray is told; the tray gets the whole chat buffer.
    const longMsg = await s.local("/local/owner-message", { text: "z".repeat(2100) });
    for (let i = 0; i < 19; i++) await s.local("/local/owner-message", { text: "note " + i });
    const stat = await s.status();
    check("C34 a tray message over 2000 characters is cut and says so; the tray gets the whole chat buffer (more than 15)", longMsg.status === 200 && longMsg.json.truncated === true && longMsg.json.max === 2000 && Array.isArray(stat.chatHistory) && stat.chatHistory.length === 20, JSON.stringify({ longMsg: longMsg.json && { truncated: longMsg.json.truncated, max: longMsg.json.max }, chat: stat.chatHistory && stat.chatHistory.length }));
    await s.stop();
  }

  // ---------------------------------------------------------------- C35 a new table that cannot be written
  {
    const s = await startServer("c35-create", { permissions: ALLOW });
    const inc = path.join(s.logs, "collab-files", "incoming");
    fs.mkdirSync(inc, { recursive: true });
    const g = crypto.randomBytes(16).toString("hex");
    fs.writeFileSync(path.join(inc, g + ".blob"), "spec");
    const body = { title: "Spec", task: "Write the spec", attachments: [{ incoming: g, name: "spec.txt", size: 4, mime: "text/plain" }] };
    // A file where the tables' folder should be: no table can be written.
    const blocker = path.join(s.logs, "collab");
    fs.rmSync(blocker, { recursive: true, force: true });
    fs.writeFileSync(blocker, "not a folder");
    const bad = await s.owner("create", body);
    const sum = await s.status();
    const leftover = fs.existsSync(path.join(s.logs, "collab-files")) ? fs.readdirSync(path.join(s.logs, "collab-files")).filter((x) => x !== "incoming") : [];
    fs.rmSync(blocker, { force: true });
    const ok = await s.owner("create", body);
    const okId = ok.json && ok.json.table && ok.json.table.id;
    check("C35 a new table that cannot be written is refused with SAVE_FAILED and leaves nothing; the same copied file works on a retry", bad.status === 500 && bad.json.error === "SAVE_FAILED" && sum.collab.tables.length === 0 && leftover.length === 0 && ok.status === 200 && ok.json.table.attachments.length === 1 && fs.existsSync(path.join(s.logs, "collab-files", okId, "A1.blob")) && !fs.existsSync(path.join(inc, g + ".blob")), JSON.stringify({ bad: bad.json, tables: sum.collab && sum.collab.tables.length, leftover, ok: ok.json && ok.json.table }));
    await s.stop();
  }

  // ---------------------------------------------------------------- C36 owner-only retention and deletion
  {
    const s = await startServer("c36-history-retention", { permissions: ALLOW });
    const inc = path.join(s.logs, "collab-files", "incoming");
    const snapshot = (id) => path.join(s.logs, "collab", id + ".json");
    const files = (id) => path.join(s.logs, "collab-files", id);
    fs.mkdirSync(inc, { recursive: true });
    async function create(title) {
      const g = crypto.randomBytes(16).toString("hex");
      fs.writeFileSync(path.join(inc, g + ".blob"), title);
      const r = await s.owner("create", { title, task: "Keep or delete this synthetic table", attachments: [{ incoming: g, name: "test.txt", mime: "text/plain" }] });
      if (r.status !== 200) throw new Error("C36 create failed: " + JSON.stringify(r));
      return r.json.table;
    }
    const kept = await create("kept"), manual = await create("manual"), expired = await create("expired"), interrupted = await create("interrupted");
    const act = (t) => ({ table: t.id, expectedClosedAt: t.closedAt || t.updatedAt || "", expectedReopenCount: (t.reopens || []).length });
    const openDelete = await s.owner("delete", act(manual));
    check("C36 deleting an open table is refused", openDelete.status === 409 && openDelete.json.error === "NOT_CLOSED" && fs.existsSync(snapshot(manual.id)));
    for (const t of [kept, manual, expired, interrupted]) await s.owner("close", { table: t.id });
    const original = act((await s.state(manual.id)).table);
    const unsigned = await s.owner("delete", original, "POST", false);
    const byCode = await s.owner("delete", { ...original, table: manual.code });
    const short = await s.owner("keep", { table: kept.id });
    check("C36 archive actions require tray control auth, exact id and the closing revision", unsigned.status === 403 && byCode.status === 400 && short.status === 400 && fs.existsSync(snapshot(manual.id)));
    await s.owner("reopen", { table: manual.id });
    await s.owner("close", { table: manual.id });
    const stale = await s.owner("delete", original);
    const current = act((await s.state(manual.id)).table);
    check("C36 the previously confirmed delete cannot touch a new closing round", stale.status === 409 && stale.json.error === "HISTORY_CONFLICT" && current.expectedReopenCount === 1 && fs.existsSync(files(manual.id)));
    const blocked = snapshot(manual.id);
    fs.renameSync(blocked, blocked + ".fixture");
    fs.mkdirSync(blocked);
    const refuseDelete = await s.owner("delete", current);
    const refuseKeep = await s.owner("keep", current);
    const unchanged = (await s.state(manual.id)).table;
    fs.rmdirSync(blocked);
    fs.renameSync(blocked + ".fixture", blocked);
    check("C36 a failed removal or save is reported and leaves the attachment and settings intact", refuseDelete.status === 500 && refuseDelete.json.error === "DELETE_FAILED" && refuseKeep.status === 500 && refuseKeep.json.error === "SAVE_FAILED" && unchanged.keepForever !== true && fs.existsSync(path.join(files(manual.id), "A1.blob")));
    const keepBody = act((await s.state(kept.id)).table);
    const keep = await s.owner("keep", keepBody), again = await s.owner("keep", keepBody);
    const h = (await s.owner("history", null, "GET")).json.tables.find((t) => t.id === kept.id);
    check("C36 Keep forever is durable, repeatable and removes the deadline only for that table", keep.status === 200 && again.status === 200 && h.keepForever === true && h.deleteAfter === null && JSON.parse(fs.readFileSync(snapshot(kept.id), "utf8")).keepForever === true);
    const removed = await s.owner("delete", current);
    const h2 = (await s.owner("history", null, "GET")).json.tables;
    check("C36 manual delete removes the snapshot, attachments and entry from memory", removed.status === 200 && removed.json.deleted === manual.id && !fs.existsSync(snapshot(manual.id)) && !fs.existsSync(files(manual.id)) && !h2.some((t) => t.id === manual.id) && fs.existsSync(files(kept.id)));
    await s.restart(() => {
      const old = new Date(Date.now() - 31 * 86400000).toISOString();
      for (const t of [kept, expired]) {
        const saved = JSON.parse(fs.readFileSync(snapshot(t.id), "utf8"));
        saved.closedAt = old;
        fs.writeFileSync(snapshot(t.id), JSON.stringify(saved));
      }
      fs.renameSync(snapshot(interrupted.id), snapshot(interrupted.id) + ".deleting");
    });
    const h3 = (await s.owner("history", null, "GET")).json.tables;
    check("C36 startup purges expired and interrupted deletes but never purges a kept table", h3.some((t) => t.id === kept.id && t.keepForever) && fs.existsSync(files(kept.id)) && !fs.existsSync(snapshot(expired.id)) && !fs.existsSync(files(expired.id)) && !fs.existsSync(snapshot(interrupted.id) + ".deleting") && !fs.existsSync(files(interrupted.id)));
    const deleteKept = await s.owner("delete", act((await s.state(kept.id)).table));
    check("C36 a kept table can still be deleted explicitly", deleteKept.status === 200 && !fs.existsSync(snapshot(kept.id)) && !fs.existsSync(files(kept.id)));
    await s.stop();
  }

  // ---------------------------------------------------------------- C37 recognize pixels (not the file name): Windows OCR when available.
  {
    const s = await startServer("c37-image-ocr", { permissions: ALLOW });
    const incoming = path.join(s.logs, "collab-files", "incoming");
    fs.mkdirSync(incoming, { recursive: true });
    const glyph = crypto.randomBytes(16).toString("hex"), blank = crypto.randomBytes(16).toString("hex");
    const glyphFile = path.join(incoming, glyph + ".blob"), blankFile = path.join(incoming, blank + ".blob");
    let ocrReady = false;
    if (process.platform === "win32") {
      const draw = [
        "$ErrorActionPreference = 'Stop'", "Add-Type -AssemblyName System.Drawing",
        "$bitmap = [Drawing.Bitmap]::new(520, 112)", "$gfx = [Drawing.Graphics]::FromImage($bitmap)",
        "$font = [Drawing.Font]::new('Arial', 44, [Drawing.FontStyle]::Bold)",
        "try { $gfx.Clear([Drawing.Color]::White); $bitmap.Save($env:ZIDE_OCR_BLANK, [Drawing.Imaging.ImageFormat]::Png); $gfx.DrawString('123 456', $font, [Drawing.Brushes]::Black, 30, 18); $bitmap.Save($env:ZIDE_OCR_GLYPH, [Drawing.Imaging.ImageFormat]::Png) } finally { $font.Dispose(); $gfx.Dispose(); $bitmap.Dispose() }",
        "try { Add-Type -AssemblyName System.Runtime.WindowsRuntime; $null = [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]; if ($null -ne [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()) { [Console]::Write('ready') } } catch {}",
      ].join("\n");
      const ps = path.join(process.env.SystemRoot || "C:\\Windows", "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
      const drawRun = spawnSync(ps, ["-NoProfile", "-NonInteractive", "-EncodedCommand", Buffer.from(draw, "utf16le").toString("base64")], {
        windowsHide: true, timeout: 15000, encoding: "utf8", env: { ...process.env, ZIDE_OCR_GLYPH: glyphFile, ZIDE_OCR_BLANK: blankFile },
      });
      if (drawRun.status !== 0) throw new Error("C37 could not draw its synthetic fixtures: " + drawRun.stderr);
      ocrReady = drawRun.stdout.trim() === "ready";
    } else {
      const pixel = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64");
      fs.writeFileSync(glyphFile, pixel); fs.writeFileSync(blankFile, pixel);
    }
    const made = await s.owner("create", { title: "Synthetic OCR", task: "Read this synthetic fixture", attachments: [
      { incoming: glyph, name: "fixture.png", mime: "image/png" }, { incoming: blank, name: "blank.png", mime: "image/png" },
    ] });
    if (made.status !== 200) throw new Error("C37 fixture not attached: " + JSON.stringify(made));
    const a = await s.newSession();
    await a.collab("reader", { action: "join", table: made.json.table.code, brief: "Read this synthetic fixture" });
    async function recognize(id, n) {
      const r = await rpc(a, { jsonrpc: "2.0", id: n, method: "tools/call", params: { name: "collab", arguments: { action: "read", attachment: id, ocr: true, agent: "reader" } } });
      const result = r.json?.result || {};
      const content = result.content || [];
      return { error: !!result.isError, text: content.map((c) => c.text || "").join("\n"), onlyText: content.length > 0 && content.every((c) => c.type === "text") };
    }
    const recognized = await recognize("A1", 9351), empty = await recognize("A2", 9352);
    let ocrDiag = "";
    if (process.platform === "win32" && ocrReady && recognized.error) {
      const m = fs.readFileSync(serverSrc, "utf8").match(/const COLLAB_OCR_SCRIPT = Buffer\.from\(\[([\s\S]*?)\]\.join\("\\n"\), "utf16le"\)\.toString\("base64"\);/);
      if (m) {
        const ps = path.join(process.env.SystemRoot || "C:\\Windows", "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        const probe = (label, args, env) => {
          const t0 = Date.now();
          const r = spawnSync(ps, args, { windowsHide: true, timeout: 8000, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], env });
          console.log(`OCR_DIAG ${label}: ${Date.now() - t0}ms st=${r.status} sig=${r.signal} err=${r.error?.code || ""} out=${JSON.stringify((r.stdout || "").slice(0, 120))} errText=${JSON.stringify((r.stderr || "").replace(/\s+/g, " ").slice(0, 400))}`);
        };
        const tiny = "$ProgressPreference='SilentlyContinue'; [Console]::Error.WriteLine('T0'); Add-Type -AssemblyName System.Runtime.WindowsRuntime; $null=[Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]; $e=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages(); [Console]::WriteLine($null -ne $e)";
        const tinyEnc = Buffer.from(tiny, "utf16le").toString("base64");
        const rawLines = Function("return [" + m[1] + "]")();
        const traced = ["$ProgressPreference='SilentlyContinue'", "[Console]::Error.WriteLine('S0')", ...rawLines.flatMap((l, idx) => [`[Console]::Error.WriteLine('L${idx + 1}')`, l])].join("\r\n");
        const ps1 = path.join(incoming, "diag-ocr.ps1");
        fs.writeFileSync(ps1, traced, "utf8");
        const fullEnc = Buffer.from(rawLines.join("\n"), "utf16le").toString("base64");
        probe("A_full_tiny", ["-NoProfile", "-NonInteractive", "-EncodedCommand", tinyEnc], { ...process.env });
        probe("B_clean_tiny", ["-NoProfile", "-NonInteractive", "-EncodedCommand", tinyEnc], cleanEnv({}));
        probe("C_clean_file", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", ps1], cleanEnv({ ZIDE_OCR_IMAGE: glyphFile }));
        probe("D_full_file", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", ps1], { ...process.env, ZIDE_OCR_IMAGE: glyphFile });
        probe("E_full_enc", ["-NoProfile", "-NonInteractive", "-EncodedCommand", fullEnc], { ...process.env, ZIDE_OCR_IMAGE: glyphFile });
        ocrDiag = " (see OCR_DIAG lines above)";
      }
    }
    check("C37 OCR returns just the selected pixels' text without image data or a disk path (or explicit unavailability)", recognized.onlyText && !recognized.text.includes(s.logs) && (ocrReady ? !recognized.error && /123\s*456/.test(recognized.text) : recognized.error && /OCR_UNAVAILABLE/.test(recognized.text)), recognized.text + ocrDiag);
    check("C37 a blank picture is distinct from unavailable OCR", empty.onlyText && (ocrReady ? !empty.error && /OCR_NO_TEXT/.test(empty.text) : empty.error && /OCR_UNAVAILABLE/.test(empty.text)), empty.text);
    await s.stop();
  }

  // ---------------------------------------------------------------- C38 a path attachment: only a pointer the owner gave
  {
    const s = await startServer("c38-path-attachment", { permissions: ALLOW });
    const own = fs.mkdtempSync(path.join(base, "owner-files-"));
    const folder = path.join(own, "Проект");
    fs.mkdirSync(path.join(folder, "src"), { recursive: true });
    fs.writeFileSync(path.join(folder, "src", "main.txt"), "hello");
    const file = path.join(own, "заметка.txt");
    fs.writeFileSync(file, "Привет из пути");
    const inc = path.join(s.logs, "collab-files", "incoming");
    fs.mkdirSync(inc, { recursive: true });
    const g = crypto.randomBytes(16).toString("hex");
    fs.writeFileSync(path.join(inc, g + ".blob"), "copied");
    const tableFiles = (id) => path.join(s.logs, "collab-files", id);
    const made = await s.owner("create", { title: "Paths", task: "Look at the attached project", attachments: [{ path: folder }, { path: file }, { incoming: g, name: "copy.txt", mime: "text/plain" }] });
    const t = (made.json && made.json.table) || {};
    const att = t.attachments || [];
    check("C38 a folder and a file are attached as paths (nothing copied; kind, name and size recorded) and a copy still works beside them",
      made.status === 200 && att.length === 3 && att[0].kind === "path" && att[0].dir === true && att[0].path === folder && att[1].kind === "path" && att[1].dir === false && att[1].name === "заметка.txt" && att[1].size === Buffer.byteLength("Привет из пути") && !att[2].kind && fs.existsSync(path.join(tableFiles(t.id), "A3.blob")) && !fs.existsSync(path.join(tableFiles(t.id), "A1.blob")) && !fs.existsSync(path.join(tableFiles(t.id), "A2.blob")),
      JSON.stringify(made.json).slice(0, 700));
    const A = await s.newSession();
    const ja = await A.collab("claude", { action: "join", table: t.code, brief: "Look at the attached project" });
    check("C38 the task block shows each path as it is", ja.text.includes("A1 folder: " + folder) && ja.text.includes("A2 file: " + file), ja.text.slice(0, 1500));
    const r1 = await A.collab("claude", { action: "read", attachment: "A1" });
    check("C38 reading a folder path gives the path and the own-tools hint, nothing from inside it", !r1.isError && r1.text.includes("A1 folder: " + folder) && /your own tools/.test(r1.text) && !r1.text.includes("main.txt"), r1.text.slice(0, 600));
    const r2 = await A.collab("claude", { action: "read", attachment: "A2" });
    check("C38 a file path is not read through collab either", !r2.isError && r2.text.includes("A2 file: " + file) && !r2.text.includes("Привет из пути"), r2.text.slice(0, 600));
    const r3 = await A.collab("claude", { action: "read", attachment: "A2", ocr: true });
    check("C38 OCR is only for copies, not for a path", r3.isError && /OCR_PATH/.test(r3.text), r3.text);
    const revise = (attachments) => s.owner("task", { table: t.id, task: "Look at the attached project and the second note", attachments, expectedTaskRev: 1 });
    const rel = await revise([{ path: "relative\\notes.txt" }]);
    const unc = await revise([{ path: "\\\\server\\share\\notes.txt" }]);
    const none = await revise([{ path: path.join(own, "missing.txt") }]);
    const twice = await revise([{ path: file }, { path: file }]);
    check("C38 a relative path, a network share, a missing path and the same path twice are refused with BAD_PATH", [rel, unc, none, twice].every((r) => r.status === 400 && r.json.error === "BAD_PATH"), [rel, unc, none, twice].map((r) => r.status + " " + JSON.stringify(r.json)).join(" | "));
    const file2 = path.join(own, "second.md");
    fs.writeFileSync(file2, "# two");
    const rev = await revise([{ id: "A1" }, { path: file2 }]);
    const saved = JSON.parse(fs.readFileSync(path.join(s.logs, "collab", t.id + ".json"), "utf8"));
    check("C38 a new version keeps a path by id and adds another path; the earlier list stays in the history", rev.status === 200 && saved.attachments.map((a) => a.id + ":" + (a.kind || "copy")).join() === "A1:path,A4:path" && saved.attachments[1].path === file2 && saved.taskHistory.at(-1).attachments.some((a) => a.id === "A2" && a.kind === "path" && a.path === file), JSON.stringify(rev.json) + " " + JSON.stringify(saved.attachments));
    await s.owner("close", { table: t.id });
    const closed = (await s.state(t.id)).table;
    const del = await s.owner("delete", { table: t.id, expectedClosedAt: closed.closedAt || closed.updatedAt || "", expectedReopenCount: (closed.reopens || []).length });
    check("C38 deleting the table removes only its copies and never touches the attached originals", del.status === 200 && !fs.existsSync(tableFiles(t.id)) && fs.existsSync(path.join(folder, "src", "main.txt")) && fs.readFileSync(file, "utf8") === "Привет из пути" && fs.existsSync(file2), JSON.stringify(del.json));
    await s.stop();
  }

  const failed = results.filter((r) => !r.ok);
  console.log(`\nTOTAL: ${results.length - failed.length}/${results.length} passed`);
  clearTimeout(watchdog);
  try { fs.rmSync(base, { recursive: true, force: true }); } catch {}
  process.exit(failed.length ? 1 : 0);
}

main().catch((e) => {
  console.error(e);
  for (const c of children) { try { c.kill(); } catch {} }
  process.exit(1);
});
