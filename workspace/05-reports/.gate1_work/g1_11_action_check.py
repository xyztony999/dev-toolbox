"""Gate 1 check (fixed): D4 PageSpec Action references vs D3 API method list.

Fixes vs v1: arrows/colons/dashes become separators; shorthand carries the full
namespace prefix (runtime.install.options / preview -> runtime.install.preview);
carry persists across lines (D4 sections use shorthand in following bullets),
resets on every full method token. Retired methods tracked separately.
"""
import re
from collections import Counter

WS = "D:/Project/dev-toolbox/workspace"
d3_path = WS + "/02-detailed/api/client-framework/api-client-framework.md"
d4_path = WS + "/02-detailed/interaction/local-developer/client-framework/client-framework.md"

d3_methods, d3_retired = set(), set()
for line in open(d3_path, encoding="utf-8"):
    m = re.match(r"^\|\s*(\d+)\s*\|\s*([a-z]+\.[a-zA-Z.]+?)\s*\|", line)
    if m:
        (d3_retired if "退役" in line else d3_methods).add(m.group(2))

DOM = r"(?:settings|project|app|runtime|legacy|git|session|service|channel|event)"
SEP = re.compile(r"[`*_\[\]{}|、，,；;+（）()　\s→：:/—―－-]+")
hits, hits_shorthand = Counter(), Counter()
prefix = None
for raw in open(d4_path, encoding="utf-8"):
    clean = raw.strip()
    for tok in SEP.split(clean):
        tok = tok.strip("。！!？?=\"\"''")
        if not tok:
            continue
        m = re.match(r"^" + DOM + r"\.[a-zA-Z][a-zA-Z.]*$", tok)
        if m:
            name = tok.rstrip(".")
            parts = name.split(".")
            resolved = None
            for i in range(len(parts), 0, -1):
                cand = ".".join(parts[:i])
                if cand in d3_methods or cand in d3_retired:
                    resolved = cand
                    break
            if resolved:
                (hits if resolved in d3_methods else hits)[resolved] += 1
                if resolved in d3_retired:
                    hits["__retired__" + resolved] += 1
                prefix = ".".join(resolved.split(".")[:-1]) + "."
            else:
                prefix = name.split(".")[0] + "."  # e.g. event. / unknown
            continue
        if prefix and re.match(r"^[a-z][a-zA-Z]+$", tok):
            cand = prefix + tok
            if cand in d3_methods:
                hits[cand] += 1
                hits_shorthand[cand] += 1
            elif cand in d3_retired:
                hits["__retired__" + cand] += 1

d4_set = {k for k in hits if not k.startswith("__retired__")}
print("D3 methods: %d | retired row: %s" % (len(d3_methods), sorted(d3_retired)))
print("D4 distinct method refs: %d (shorthand-resolved: %d)" % (len(d4_set), len(hits_shorthand)))
print("D4 total occurrences: %d" % sum(v for k, v in hits.items() if not k.startswith("__retired__")))
print("\nD3 methods NOT referenced in D4 (%d):" % len(d3_methods - d4_set))
for m in sorted(d3_methods - d4_set):
    print("  -", m)
phantom = sorted(d4_set - d3_methods)
print("\nD4 refs NOT in D3 (%d): %s" % (len(phantom), phantom))
print("retired mentions in D4:", {k: v for k, v in hits.items() if k.startswith("__retired__")})
print("\nshorthand-resolved hits:", dict(sorted(hits_shorthand.items())))
