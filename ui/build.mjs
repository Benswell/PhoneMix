import {build} from "esbuild";
import {readFileSync, writeFileSync, readdirSync} from "node:fs";
import {resolve} from "node:path";

const pkg = JSON.parse(readFileSync("package.json", "utf8"));
const wave = pkg.name === "wavecut-ui";
const result = await build({
  entryPoints: ["main.jsx"], bundle: true, target: "chrome106", minify: true,
  format: "iife", metafile: true, write: false, outfile: "app.js",
  jsx: "automatic", legalComments: "inline", charset: "utf8",
  define: {"process.env.NODE_ENV": '"production"'}
});
const file = ext => result.outputFiles.find(f => f.path.endsWith(ext)).text;
const js = file(".js"), css = file(".css");
if (wave) {
  writeFileSync("../web/workbench.js", js);
  writeFileSync("../web/workbench.css", css);
} else {
  const title = pkg.name === "phonemix-ui" ? "PhoneMix · 手机音频" : "结构手记 · 复习计划";
  const html = [
    '<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">',
    '<meta name="viewport" content="width=device-width,initial-scale=1">',
    '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; img-src data:; base-uri \'none\'; form-action \'none\'">',
    '<title>'+title+'</title><style>'+css+'</style></head>',
    '<body><div id="root"></div><script>'+js.replaceAll(/<\/script/gi, '<\\/script')+'</script></body></html>'
  ].join("");
  if (Buffer.byteLength(html) > 2000000) throw new Error("WebView2 page too large");
  writeFileSync("panel.html",html);
}
const roots = new Set();
for (const input of Object.keys(result.metafile.inputs)) {
  const match = input.match(/^(.*node_modules\/(?:@[^/]+\/)?[^/]+)/);
  if (match) roots.add(match[1]);
}
const notices = [];
for (const dir of [...roots].sort()) {
  const data = JSON.parse(readFileSync(resolve(dir, "package.json"), "utf8"));
  const license = readdirSync(dir).find(f=>/^licen[cs]e(?:\..*)?$/i.test(f));
  const embla = data.name.startsWith("embla-carousel");
  const statement = license ? readFileSync(resolve(dir,license),"utf8") :
    embla ? readFileSync("Embla-LICENSE.txt","utf8") : data.license || "see package";
  notices.push(data.name+" "+data.version+"  ·  "+data.license+"\n"+ (data.repository?.url || data.homepage || "") +"\n\n"+statement);
  if (!license && !embla) console.log("Check notice:", data.name);
}
writeFileSync("THIRD-PARTY.txt", notices.join("\n\n"+"-".repeat(76)+"\n\n"));
console.log(pkg.name, Buffer.byteLength(js), "JS bytes,", roots.size, "packages");
