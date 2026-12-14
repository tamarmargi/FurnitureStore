// Stop hook: when the turn left uncommitted changes in the git repo, keep Claude going for one more step:
// add Hebrew comments to the changed functions, then commit and push. Does nothing outside a git repo,
// when the tree is clean, or when this stop was already caused by this hook (prevents a loop).
const { execSync } = require("child_process");

let raw = "";
process.stdin.on("data", (c) => (raw += c));
process.stdin.on("end", () => {
  let input = {};
  try { input = JSON.parse(raw || "{}"); } catch { /* treat as empty */ }
  if (input.stop_hook_active) return;

  const cwd = process.env.CLAUDE_PROJECT_DIR || input.cwd || process.cwd();
  let status;
  try {
    execSync("git rev-parse --is-inside-work-tree", { cwd, stdio: "ignore" });
    // -uall lists every untracked file, so a new folder full of code is not reported as one "?? dir/" line.
    status = execSync("git status --porcelain -uall", { cwd, encoding: "utf8" }).trim();
  } catch {
    return; // not a git repo yet
  }
  if (!status) return;

  const hasCode = status.split("\n").some((l) => /\.(cs|ts)"?$/.test(l.trim()));
  const steps = hasCode
    ? "Run the hebrew-comments skill on the changed code, then run the commit-push skill."
    : "Run the commit-push skill.";
  process.stdout.write(JSON.stringify({
    decision: "block",
    reason: `There are uncommitted changes. ${steps} Then finish the turn with a one-line report.`,
  }));
});
