"""M-06 (D-429 T7): renders every input of inputs.jsonl with cmark-gfm (through the cmarkgfm wheel), with the five GFM
extensions, footnotes and the unsafe option, the same as Markup's GFM spec renderer options. Runs in CI only; never part of a
package. Usage: python3 cmark-gfm.py <dir>   (reads <dir>/inputs.jsonl, writes <dir>/cmark-gfm.jsonl)"""
import json
import os
import sys

import cmarkgfm
from cmarkgfm.cmark import Options

EXTENSIONS = ["table", "strikethrough", "autolink", "tagfilter", "tasklist"]

def main(folder):
    n = 0
    with open(os.path.join(folder, "inputs.jsonl"), encoding="utf-8") as src, \
         open(os.path.join(folder, "cmark-gfm.jsonl"), "w", encoding="utf-8", newline="\n") as dst:
        for line in src:
            if not line.strip():
                continue
            c = json.loads(line)
            # D-509/D-513: footnotes are on by default in Markup's GFM mode, as on GitHub, so cmark-gfm renders them too
            html = cmarkgfm.markdown_to_html_with_extensions(c["input"], options=Options.CMARK_OPT_UNSAFE | Options.CMARK_OPT_FOOTNOTES, extensions=EXTENSIONS)
            dst.write(json.dumps({"id": c["id"], "html": html}) + "\n")
            n += 1
    print(f"cmark-gfm: {n} inputs rendered")

if __name__ == "__main__":
    main(sys.argv[1])
