#!/usr/bin/env python3
"""
Extracts the two embedded script bodies from MdViewer/Core/HtmlDocumentBuilder.cs
(the inline polyfills + the ES5 live-viewer runtime) and writes them to a single
.js file so CI can validate syntax with `node --check`.

The embedded scripts exist as C# verbatim strings where a literal double-quote is
escaped by doubling it ("" -> "), so we unescape accordingly.

Usage:
    python tools/check_embedded_js.py [output.js]

Exit code is 0 on success; on any extraction failure it prints diagnostics and exits 1.
"""

import sys

SRC = "MdViewer/Core/HtmlDocumentBuilder.cs"
OUT = sys.argv[1] if len(sys.argv) > 1 else "build_embedded_js_check.js"


def main():
    with open(SRC, "r", encoding="utf-8") as f:
        cs = f.read()

    pieces = []

    # --- 1) Polyfill script (plain verbatim string) ---
    poly_marker = "private static string GetIe11DomPolyfillsScript()"
    p_idx = cs.index(poly_marker)
    p_body = cs[p_idx:]
    p_start = p_body.index('@"') + 2
    p_end = p_body.index('";', p_start)
    poly = p_body[p_start:p_end].replace('""', '"')
    pieces.append(poly)

    # --- 2) ES5 live-viewer runtime (verbatim string concatenated with DOC_NS literal) ---
    rt_marker = "private static string GetEs5TemplateAndBridgeRuntimeScript"
    rt_idx = cs.index(rt_marker)
    rt_end = cs.index(poly_marker)
    raw = cs[rt_idx:rt_end]

    first_v = raw.index('return @"') + len('return @"')
    second_v = raw.index('+ @"', first_v)
    part1 = raw[first_v:raw.rindex('"', first_v, second_v)].replace('""', '"')
    part2_start = second_v + len('+ @"')
    part2_end = raw.rindex('";')
    part2 = raw[part2_start:part2_end].replace('""', '"')
    # The DOC_NS literal is a plain C# string concat — substitute a benign value
    js_runtime = part1 + "check1234" + part2
    pieces.append(js_runtime)

    combined = "\n".join(pieces) + "\n"

    # Fail fast on ES6-only constructs that IE11/Trident cannot parse
    es6_tokens = ["=>", "const ", "let ", "[...", "`"]
    problems = [t for t in es6_tokens if t in combined]
    if problems:
        print("ES6 token(s) found in embedded scripts:", problems)
        return 1

    with open(OUT, "w", encoding="utf-8") as f:
        f.write(combined)

    print("Embedded JS extracted to", OUT, "(", len(combined.splitlines()), "lines )")
    return 0


if __name__ == "__main__":
    sys.exit(main())
