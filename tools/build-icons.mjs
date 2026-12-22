// Run with Node 24 after updating the vendored icon inputs.
import { registerHooks } from "node:module";
import { readdirSync, readFileSync, writeFileSync } from "node:fs";

registerHooks({
  resolve(specifier, context, next) {
    const relative = specifier.startsWith(".") && !specifier.endsWith(".ts");
    return next(relative ? specifier + ".ts" : specifier, context);
  },
});
const morph = await import("../third_party/morphicons/src/index.ts");
const { svgToIcon } = await import("../third_party/morphicons/src/adapters/svg.ts");
const source = new URL("../third_party/lucide-static-0.468.0/", import.meta.url);
const icons = new Map();
const lines = [];
for (const file of readdirSync(source).filter(file => file.endsWith(".svg")).sort()) {
  const name = file.slice(0, -4);
  const icon = svgToIcon(readFileSync(new URL(file, source), "utf8"));
  icons.set(name, icon);
  lines.push(name + " " + morph.cubicsToPathD(morph.iconToCubics(icon)));
}
const plan = morph.buildPlan(morph.resampleIcon(icons.get("play")), morph.resampleIcon(icons.get("pause")));
const frames = morph.allocOutputs(plan);
const spring = new morph.Spring();
const { k, c } = morph.SPRING_PRESETS.snappy;
spring.config(k, c);
spring.start();
for (let i = 1; i < 30; i++) {
  if (spring.step(1 / 30)) break;
  morph.interpLinear(plan, spring.x, frames);
  lines.push("transition" + i + " " + morph.serialize(frames, plan.items.map(() => true)));
}
writeFileSync(new URL("../assets/morphicons.paths", import.meta.url), lines.join("\n") + "\n");
console.log(icons.size + " icons, " + (lines.length - icons.size) + " transition frames");
