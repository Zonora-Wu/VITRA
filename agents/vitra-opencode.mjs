import { spawn } from "node:child_process";

// Send metadata only. Avoid spawning a process per token.
export const Vitra = async () => {
  const active = new Set();
  let last = {};
  let state = "idle";
  function publish(next, data = {}) {
    if (next === state && next !== "done") return;
    state = next;
    const p = spawn("D:/project/VITRA/VITRA.exe", ["agent", "OpenCode", next], {
      windowsHide: true, stdio: ["pipe", "ignore", "ignore"]
    });
    p.on("error", () => {});
    p.stdin?.on("error", () => {});
    p.stdin?.end(JSON.stringify(data));
  }
  return {
    event: async ({ event }) => {
      const { type, properties: props } = event;
      if (type === "message.updated" && props.info?.role === "assistant") {
        const { modelID, providerID, cost } = props.info;
        last = { model: modelID, provider: providerID, cost };
      }
      if (type === "session.status" && props.status.type === "busy") {
        active.add(props.sessionID);
        publish("working", last);
      }
      if (type === "permission.asked" || type === "question.asked") publish("wait", last);
      if (type === "permission.replied" || type === "question.replied") publish("working", last);
      if (type === "session.idle" || type === "session.error" ||
          (type === "session.status" && props.status.type === "idle")) {
        if (!active.delete(props.sessionID) || active.size) return;
        publish(type === "session.error" ? "fail" : "done", last);
      }
    }
  };
};
