import pathlib
import re
from collections import Counter

p = pathlib.Path(r"C:\ADMIN\_dev\prankshow\portal.html")
txt = p.read_text(encoding="utf-8", errors="replace")

# Extract all id="..." attributes (ignore template literals or JS strings roughly by scanning full text)
ids = re.findall(r'\bid=["\']([^"\']+)["\']', txt)
dups = {k: v for k, v in Counter(ids).items() if v > 1}
id_set = set(ids)

# Find $id('...') and getElementById('...')
refs = sorted(
    set(
        re.findall(r"\$id\(['\"]([^'\"]+)['\"]\)", txt)
        + re.findall(r"getElementById\(['\"]([^'\"]+)['\"]\)", txt)
    )
)
missing = [r for r in refs if r not in id_set]
apis = sorted(set(re.findall(r"/api/[a-zA-Z0-9_/\-]+", txt)))

print(f"LEN: {len(txt)}  LINES: {len(txt.splitlines())}")
print(f"UNIQUE_IDS: {len(id_set)}  DUP_IDS: {dups}")
print(f"HAS_NOVNC: {'novnc-frame' in txt}  HAS_RC_ACTUAL: {'rc-actual-img' in txt}  HAS_RC_FRAME: {'rc-frame' in txt}")
print(f"TOTAL_REFS: {len(refs)}  MISSING_REFS: {len(missing)}")
if missing:
    print("MISSING:", ", ".join(missing))
print(f"API_COUNT: {len(apis)}")
print("APIS:", ", ".join(apis))
