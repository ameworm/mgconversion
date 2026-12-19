import json, os, re, sys

src = sys.argv[1] if len(sys.argv) > 1 else "factions.txt"
out = src.rsplit(".", 1)[0] + ".html"
FEELS = ["love", "like", "meh", "dislike", "hate"]

nodes, links = [], []
listing = False
for line in open(src):
    line = line.strip()
    if not line or line.startswith("#"):
        continue
    if line == "factions:":
        listing = True
        continue
    m = re.match(r"(.+?)\s*>\s*(.+?)\s*:\s*(\w+)\s*(?:\|\s*(.*))?$", line)
    if m:
        listing = False
        a, b, feel, why = m.groups()
        if feel not in FEELS:
            sys.exit(f"dunno the feeling '{feel}' in: {line}")
        links.append({"a": a, "b": b, "feel": feel, "why": why or ""})
    elif listing:
        name, _, col = line.partition("=")
        nodes.append({"name": name.strip(), "color": col.strip() or "#8a7a66"})

known = {n["name"] for n in nodes}
for l in links:
    for n in (l["a"], l["b"]):
        if n not in known:
            known.add(n)
            nodes.append({"name": n, "color": "#8a7a66"})

about, cur = {}, None
about_path = os.path.join(os.path.dirname(os.path.abspath(src)), "about.txt")
if os.path.exists(about_path):
    for line in open(about_path):
        if line.startswith("#"):
            continue
        if line.startswith("=="):
            cur = line[2:].strip()
            about[cur] = []
        elif cur:
            about[cur].append(line.rstrip("\n"))
for n in nodes:
    text = "\n".join(about.get(n["name"], [])).strip()
    n["about"] = [p.replace("\n", " ") for p in re.split(r"\n\s*\n", text) if p.strip()]
for name in about:
    if name not in known:
        print(f"about.txt has '{name}' but factions.txt doesnt")

page = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "factions_page.html")).read()
open(out, "w").write(page.replace("__DATA__", json.dumps({"nodes": nodes, "links": links})))
print("made", out)
