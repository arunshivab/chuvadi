// M-06 (D-429 T7): renders every input of inputs.jsonl with commonmark.js (CommonMark 0.31.2), unsafe mode, so raw HTML
// and every URL are kept, the same as Markup's spec renderer options. Runs in CI only; never part of a package.
// Usage: node commonmark-js.mjs <dir>   (reads <dir>/inputs.jsonl, writes <dir>/commonmark-js.jsonl)
import fs from 'node:fs';
import path from 'node:path';
import * as commonmark from 'commonmark';

const dir = process.argv[2];
const parser = new commonmark.Parser();
const renderer = new commonmark.HtmlRenderer({ safe: false });
const lines = fs.readFileSync(path.join(dir, 'inputs.jsonl'), 'utf8').split('\n');
const out = fs.openSync(path.join(dir, 'commonmark-js.jsonl'), 'w');
let n = 0;
for (const line of lines) {
  if (!line) continue;
  const c = JSON.parse(line);
  const html = renderer.render(parser.parse(c.input));
  fs.writeSync(out, JSON.stringify({ id: c.id, html }) + '\n');
  n++;
}
fs.closeSync(out);
console.log(`commonmark.js: ${n} inputs rendered`);
